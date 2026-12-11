using System.Formats.Asn1;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using OneApp.Cli.Packaging;

namespace OneApp.Cli.Android;

/// <summary>
/// Writes an Android App Bundle: a zip with one module, <c>base</c>, laid out as the bundle format documents (developer.android.com, "The Android App
/// Bundle format"), plus <c>BundleConfig.pb</c>, signed with a JAR signature (the form the store's upload check reads) in managed code.
/// </summary>
internal static class BundleWriter
{
    private const string OidSha256 = "2.16.840.1.101.3.4.2.1";
    private const string OidData = "1.2.840.113549.1.7.1";
    private const string OidSignedData = "1.2.840.113549.1.7.2";

    /// <summary>Builds the bundle from aapt2's proto-format module zip, the activity's dex and the app's libraries. Returns the certificate's SHA-256 as hex.</summary>
    internal static string Write(string moduleZip, string dex, List<(string Abi, string File)> libraries, string library, string output, X509Certificate2 cert, List<(string Name, string File)>? assets = null, IReadOnlyList<string>? moreDex = null)
    {
        var entries = new List<(string Name, byte[] Data, bool Store)>();
        using (var zip = ZipFile.OpenRead(moduleZip))
        {
            foreach (var e in zip.Entries.Where(e => !e.FullName.EndsWith('/')))
            {
                using var s = e.Open();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                var name = e.FullName == "AndroidManifest.xml" ? "base/manifest/AndroidManifest.xml" : "base/" + e.FullName;
                entries.Add((name, ms.ToArray(), false));
            }
        }

        entries.Add(("base/dex/classes.dex", File.ReadAllBytes(dex), false));
        for (var i = 0; i < (moreDex?.Count ?? 0); i++)
        {
            entries.Add(($"base/dex/classes{i + 2}.dex", File.ReadAllBytes(moreDex![i]), false));
        }

        foreach (var (abi, file) in libraries)
        {
            // Left uncompressed so the device can map the library straight from the installed split.
            entries.Add(($"base/lib/{abi}/lib{library}.so", File.ReadAllBytes(file), true));
        }

        foreach (var (name, file) in assets ?? [])
        {
            entries.Add(("base/assets/" + name, File.ReadAllBytes(file), false));
        }

        entries.Add(("BundleConfig.pb", BundleConfig(), false));

        // JAR signature: a manifest of every entry's digest, a signature file over the manifest, and the PKCS #7 signature of that file.
        var manifest = new StringBuilder("Manifest-Version: 1.0\r\nCreated-By: oneapp\r\n\r\n");
        var sections = new List<(string Name, string Section)>();
        foreach (var (name, data, _) in entries)
        {
            var section = $"Name: {name}\r\nSHA-256-Digest: {Convert.ToBase64String(SHA256.HashData(data))}\r\n\r\n";
            sections.Add((name, section));
            manifest.Append(section);
        }

        var mf = Encoding.UTF8.GetBytes(manifest.ToString());
        var sf = new StringBuilder($"Signature-Version: 1.0\r\nCreated-By: oneapp\r\nSHA-256-Digest-Manifest: {Convert.ToBase64String(SHA256.HashData(mf))}\r\n\r\n");
        foreach (var (name, section) in sections)
        {
            sf.Append($"Name: {name}\r\nSHA-256-Digest: {Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(section)))}\r\n\r\n");
        }

        var sfBytes = Encoding.UTF8.GetBytes(sf.ToString());
        var block = SignatureBlock(sfBytes, cert);
        var ext = cert.GetRSAPublicKey() is not null ? "RSA" : "EC";

        if (File.Exists(output))
        {
            File.Delete(output);
        }

        using (var zip = ZipFile.Open(output, ZipArchiveMode.Create))
        {
            Add(zip, "META-INF/MANIFEST.MF", mf, false);
            Add(zip, "META-INF/ONEAPP.SF", sfBytes, false);
            Add(zip, "META-INF/ONEAPP." + ext, block, false);
            foreach (var (name, data, store) in entries)
            {
                Add(zip, name, data, store);
            }
        }

        return Convert.ToHexString(SHA256.HashData(cert.RawData)).ToLowerInvariant();
    }

    private static void Add(ZipArchive zip, string name, byte[] data, bool store)
    {
        var e = zip.CreateEntry(name, store ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
        using var s = e.Open();
        s.Write(data);
    }

    // BundleConfig { Bundletool bundletool = 1 { string version = 2 } }: names the tool that made the bundle. Everything else keeps its default.
    private static byte[] BundleConfig()
    {
        var version = Encoding.UTF8.GetBytes("1.0.0");
        var inner = new List<byte> { 0x12, (byte)version.Length };
        inner.AddRange(version);
        var outer = new List<byte> { 0x0A, (byte)inner.Count };
        outer.AddRange(inner);
        return [.. outer];
    }

    // A detached PKCS #7 SignedData (RFC 2315) over the signature file: no content, the signer's certificate chain, one signer.
    private static byte[] SignatureBlock(byte[] data, X509Certificate2 cert)
    {
        var (signature, algorithm) = MsixSigner.Sign(cert, data);
        var w = new AsnWriter(AsnEncodingRules.DER);
        using (w.PushSequence())
        {
            w.WriteObjectIdentifier(OidSignedData);
            using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            using (w.PushSequence())
            {
                w.WriteInteger(1);
                using (w.PushSetOf())
                {
                    Algorithm(w, OidSha256, nullParameters: true);
                }

                using (w.PushSequence())
                {
                    w.WriteObjectIdentifier(OidData);
                }

                using (w.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0)))
                {
                    foreach (var c in MsixSigner.ChainFor(cert))
                    {
                        w.WriteEncodedValue(c.RawData);
                    }
                }

                using (w.PushSetOf())
                using (w.PushSequence())
                {
                    w.WriteInteger(1);
                    using (w.PushSequence())
                    {
                        w.WriteEncodedValue(cert.IssuerName.RawData);
                        w.WriteIntegerUnsigned(cert.GetSerialNumber().AsSpan().ToArray().Reverse().ToArray());
                    }

                    Algorithm(w, OidSha256, nullParameters: true);
                    Algorithm(w, algorithm, nullParameters: algorithm == MsixSigner.OidRsa);
                    w.WriteOctetString(signature);
                }
            }
        }

        return w.Encode();
    }

    private static void Algorithm(AsnWriter w, string oid, bool nullParameters)
    {
        using (w.PushSequence())
        {
            w.WriteObjectIdentifier(oid);
            if (nullParameters)
            {
                w.WriteNull();
            }
        }
    }
}
