using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OneApp.Cli.Android;

/// <summary>
/// Signs an APK with APK Signature Scheme v2 (Android 7 and later; the packages here need Android 8): the zip's three sections are digested
/// in 1 MiB chunks, the digest is signed, and the signature goes in a block between the entries and the central directory. Written from the
/// published scheme (source.android.com, "APK Signature Scheme v2"), in managed code, so a JDK's <c>apksigner</c> is not needed.
/// </summary>
internal static class ApkSigner
{
    private const int ChunkSize = 1 << 20;
    private const uint V2BlockId = 0x7109871a;
    private const uint RsaPkcs1Sha256 = 0x0103;
    private const uint EcdsaSha256 = 0x0201;

    /// <summary>Reads a PKCS#12 key store (the file's one certificate with its private key).</summary>
    internal static X509Certificate2 LoadKeyStore(string path, string password)
    {
        try
        {
            var cert = X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.Exportable);
            if (!cert.HasPrivateKey)
            {
                throw new CliException("keystore_no_key", $"'{path}' holds a certificate without its private key.", 2);
            }

            return cert;
        }
        catch (CryptographicException ex)
        {
            throw new CliException("keystore_unreadable", $"'{path}' is not a PKCS#12 key store, or the password is wrong ({ex.Message}). A Java keystore converts with: keytool -importkeystore -srckeystore old.jks -destkeystore new.p12 -deststoretype pkcs12.", 2);
        }
    }

    /// <summary>The per-user key that signs development builds, made on first use (an RSA key and a self-signed certificate, valid 30 years).</summary>
    internal static X509Certificate2 DebugKey(out string path)
    {
        var dir = Path.GetDirectoryName(AndroidSigning.DebugKeyPath())!;
        path = AndroidSigning.DebugKeyPath();
        const string password = "android";
        if (File.Exists(path))
        {
            return LoadKeyStore(path, password);
        }

        Directory.CreateDirectory(dir);
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=OneApp Debug, O=Android, C=US", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(30));
        var pfx = made.Export(X509ContentType.Pkcs12, password);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, pfx);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temp, path, overwrite: true);
        return LoadKeyStore(path, password);
    }

    /// <summary>Signs <paramref name="unsigned"/> (already zip-aligned) into <paramref name="output"/>. Returns the certificate's SHA-256 as hex.</summary>
    internal static string Sign(string unsigned, string output, X509Certificate2 certificate)
    {
        var data = File.ReadAllBytes(unsigned);
        var eocd = FindEndOfCentralDirectory(data);
        var cdSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(eocd + 12));
        var cdOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(eocd + 16));
        if ((long)cdOffset + cdSize != eocd)
        {
            throw new CliException("apk_malformed", "The package's central directory does not end where its end record starts; it cannot be signed.", 1);
        }

        var digest = ContentDigest(data, (int)cdOffset, eocd);
        byte[] signature;
        bool isRsa;
        using (var probe = certificate.GetRSAPrivateKey())
        {
            isRsa = probe is not null;
        }

        var algorithm = isRsa ? RsaPkcs1Sha256 : EcdsaSha256;
        var signedData = SignedData(algorithm, digest, certificate.RawData);
        if (isRsa)
        {
            using var rsa = certificate.GetRSAPrivateKey()!;
            signature = rsa.SignData(signedData, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        else
        {
            using var ec = certificate.GetECDsaPrivateKey() ?? throw new CliException("keystore_no_key", "The key store's key is neither RSA nor ECDSA; Android packages are signed with one of those.", 2);
            signature = ec.SignData(signedData, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }

        var sig = Concat(U32(algorithm), Prefixed(signature));
        var signer = Concat(Prefixed(signedData), Prefixed(Prefixed(sig)), Prefixed(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
        var value = Prefixed(Prefixed(signer));
        var pair = Concat(U64((ulong)value.Length + 4), U32(V2BlockId), value);
        var blockSize = (ulong)pair.Length + 8 + 16;
        var block = Concat(U64(blockSize), pair, U64(blockSize), "APK Sig Block 42"u8.ToArray());

        using (var o = File.Create(output))
        {
            o.Write(data, 0, (int)cdOffset);
            o.Write(block);
            o.Write(data, (int)cdOffset, eocd - (int)cdOffset);
            var end = data.AsSpan(eocd).ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(end.AsSpan(16), cdOffset + (uint)block.Length);
            o.Write(end);
        }

        return Convert.ToHexString(SHA256.HashData(certificate.RawData)).ToLowerInvariant();
    }

    private static int FindEndOfCentralDirectory(byte[] data)
    {
        // The end record is 22 bytes plus a comment of up to 65535 bytes, at the very end.
        for (var i = data.Length - 22; i >= Math.Max(0, data.Length - 22 - 65535); i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i)) == 0x06054b50
                && BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i + 20)) == data.Length - i - 22)
            {
                return i;
            }
        }

        throw new CliException("apk_malformed", "The package has no zip end record.", 1);
    }

    // The digest of the three sections as the scheme defines it: each is cut into 1 MiB chunks, each chunk digested with a 0xa5 prefix and its
    // length, and the chunk digests digested again with a 0x5a prefix and their count.
    private static byte[] ContentDigest(byte[] data, int cdOffset, int eocd)
    {
        var chunks = new List<byte[]>();
        foreach (var (start, end) in new[] { (0, cdOffset), (cdOffset, eocd), (eocd, data.Length) })
        {
            for (var at = start; at < end; at += ChunkSize)
            {
                var len = Math.Min(ChunkSize, end - at);
                var prefix = new byte[5];
                prefix[0] = 0xa5;
                BinaryPrimitives.WriteInt32LittleEndian(prefix.AsSpan(1), len);
                using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                h.AppendData(prefix);
                h.AppendData(data.AsSpan(at, len));
                chunks.Add(h.GetHashAndReset());
            }
        }

        var top = new byte[5];
        top[0] = 0x5a;
        BinaryPrimitives.WriteInt32LittleEndian(top.AsSpan(1), chunks.Count);
        using var all = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        all.AppendData(top);
        foreach (var c in chunks)
        {
            all.AppendData(c);
        }

        return all.GetHashAndReset();
    }

    private static byte[] SignedData(uint algorithm, byte[] digest, byte[] certificate)
    {
        var digests = Prefixed(Prefixed(Concat(U32(algorithm), Prefixed(digest))));
        var certificates = Prefixed(Prefixed(certificate));
        var attributes = Prefixed([]);
        return Concat(digests, certificates, attributes);
    }

    private static byte[] U32(uint v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        return b;
    }

    private static byte[] U64(ulong v)
    {
        var b = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(b, v);
        return b;
    }

    private static byte[] Prefixed(byte[] body) => Concat(U32((uint)body.Length), body);

    private static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(p => p.Length)];
        var at = 0;
        foreach (var p in parts)
        {
            p.CopyTo(result, at);
            at += p.Length;
        }

        return result;
    }
}
