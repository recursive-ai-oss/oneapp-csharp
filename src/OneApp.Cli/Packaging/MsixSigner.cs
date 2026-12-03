using System.Buffers.Binary;
using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace OneApp.Cli.Packaging;

/// <summary>
/// Signs an MSIX package with an Authenticode signature, in safe managed code, so a package can be signed on Linux and macOS as well as on
/// Windows with no Windows SDK.
/// </summary>
/// <remarks>
/// An MSIX is signed by adding one more part, <c>AppxSignature.p7x</c>, to the zip. The part is the four bytes <c>PKCX</c> and a PKCS #7
/// (RFC 2315 / CMS, RFC 5652) SignedData whose content is an Authenticode <c>SpcIndirectDataContent</c>. Its digest is not of one file: it is the
/// bytes <c>APPX</c> followed by four tagged SHA-256 hashes, of the zip's file records (<c>AXPC</c>), its central directory (<c>AXCD</c>), the
/// content types part (<c>AXCT</c>) and the block map (<c>AXBM</c>). The signer's certificate must have the code-signing extended key usage and
/// its subject must equal the manifest's publisher. An RFC 3161 timestamp, when asked for, is attached as the Authenticode counter-signature
/// attribute so the signature stays valid after the certificate expires.
/// </remarks>
internal static class MsixSigner
{
    private const string SignatureName = "AppxSignature.p7x";
    private const string OidSha256 = "2.16.840.1.101.3.4.2.1";
    private const string OidSignedData = "1.2.840.113549.1.7.2";
    private const string OidSpcIndirectData = "1.3.6.1.4.1.311.2.1.4";
    private const string OidSpcSipInfo = "1.3.6.1.4.1.311.2.1.30";
    private const string OidSpcOpusInfo = "1.3.6.1.4.1.311.2.1.12";
    private const string OidContentType = "1.2.840.113549.1.9.3";
    private const string OidMessageDigest = "1.2.840.113549.1.9.4";
    internal const string OidRsa = "1.2.840.113549.1.1.1";
    private const string OidEcdsaSha256 = "1.2.840.10045.4.3.2";
    private const string OidRfc3161CounterSignature = "1.3.6.1.4.1.311.3.3.1";
    private const string OidCodeSigning = "1.3.6.1.5.5.7.3.3";

    // The identifier Windows gives the package signing format (SIP), as the 16 bytes of a GUID in the order they are stored.
    private static readonly byte[] SipGuid = [0x4B, 0xDF, 0xC5, 0x0A, 0x07, 0xCE, 0xE2, 0x4D, 0xB7, 0x6E, 0x23, 0xC8, 0x39, 0xA0, 0x9F, 0xD1];

    /// <summary>Loads the signing certificate with its private key from a .pfx file or, on Windows, the certificate stores.</summary>
    /// <exception cref="CliException"><c>cert_missing</c>, <c>cert_password</c>, <c>cert_not_found</c>, <c>cert_no_key</c>, <c>cert_store_unavailable</c>.</exception>
    internal static X509Certificate2 LoadCertificate(WindowsSigningSettings settings)
    {
        X509Certificate2 cert;
        if (settings.CertificateFile is { } file)
        {
            if (!File.Exists(file))
            {
                throw new CliException("cert_missing", $"The signing certificate '{file}' does not exist.", 2);
            }

            try
            {
                // The key stays in memory where the system allows it; macOS has no ephemeral key sets, so its default storage is used.
                cert = X509CertificateLoader.LoadPkcs12FromFile(file, settings.Password, OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet);
            }
            catch (CryptographicException ex)
            {
                throw new CliException("cert_password", $"'{file}' could not be opened as a .pfx ({ex.Message.Trim()}). The password is wrong or unset: put it in ONEAPP_WINDOWS_CERT_PASSWORD or the \"password\" key of the signing file.", 2);
            }
        }
        else
        {
            if (!OperatingSystem.IsWindows())
            {
                throw new CliException("cert_store_unavailable", "A certificate thumbprint names a certificate in the Windows certificate store; on this system use a .pfx file (--cert).", 2);
            }

            cert = FindInStore(settings.Thumbprint!);
        }

        if (!cert.HasPrivateKey)
        {
            throw new CliException("cert_no_key", $"The certificate '{cert.Subject}' has no private key, so it cannot sign.", 2);
        }

        var now = DateTime.UtcNow;
        if (now < cert.NotBefore.ToUniversalTime() || now > cert.NotAfter.ToUniversalTime())
        {
            throw new CliException("cert_expired", $"The certificate '{cert.Subject}' is not valid now (valid {cert.NotBefore:u} to {cert.NotAfter:u}).", 2);
        }

        foreach (var ext in cert.Extensions)
        {
            if (ext is X509EnhancedKeyUsageExtension eku && !eku.EnhancedKeyUsages.Cast<Oid>().Any(o => o.Value == OidCodeSigning))
            {
                throw new CliException("cert_not_code_signing", $"The certificate '{cert.Subject}' is not allowed to sign code: its extended key usage lacks Code Signing (1.3.6.1.5.5.7.3.3).", 2);
            }
        }

        return cert;
    }

    private static X509Certificate2 FindInStore(string thumbprint)
    {
        foreach (var location in new[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine })
        {
            using var store = new X509Store(StoreName.My, location, OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            foreach (var c in store.Certificates)
            {
                var match = thumbprint.Length == 40
                    ? string.Equals(c.Thumbprint, thumbprint, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(c.GetCertHashString(HashAlgorithmName.SHA256), thumbprint, StringComparison.OrdinalIgnoreCase);
                if (match)
                {
                    return c;
                }
            }
        }

        throw new CliException("cert_not_found", $"No certificate with thumbprint {thumbprint} is in the current user's or the computer's personal store.", 2);
    }

    /// <summary>The manifest's publisher must be the certificate's subject, or Windows refuses the package.</summary>
    /// <exception cref="CliException"><c>publisher_mismatch</c> naming both.</exception>
    internal static void CheckPublisher(X509Certificate2 cert, string publisher) => CheckPublisher(cert.SubjectName, publisher);

    /// <summary>The check on a subject name alone.</summary>
    internal static void CheckPublisher(X500DistinguishedName subject, string publisher)
    {
        if (!SameName(subject, publisher))
        {
            throw new CliException("publisher_mismatch", $"The package publisher '{publisher}' is not the signing certificate's subject '{subject.Name}'. Windows only installs a package whose publisher equals the subject: pass --publisher \"{subject.Name}\" (or leave the publisher unset to use it).", 2);
        }
    }

    private static bool SameName(X500DistinguishedName subject, string publisher)
    {
        try
        {
            var other = new X500DistinguishedName(publisher);
            if (subject.RawData.AsSpan().SequenceEqual(other.RawData))
            {
                return true;
            }

            // The same name written with other spacing or letter case in the keys: compare the readable forms.
            static string Norm(X500DistinguishedName n) => string.Join(",", n.Name.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
            return Norm(subject) == Norm(other);
        }
        catch (CryptographicException)
        {
            throw new CliException("bad_publisher", $"'{publisher}' is not an X.500 name such as \"CN=Example, O=Example Ltd\".", 2);
        }
    }

    /// <summary>Adds <c>AppxSignature.p7x</c> to the package in place. The package must have been written with the signature part reserved in its content types.</summary>
    /// <param name="file">The unsigned .msix.</param>
    /// <param name="cert">The signing certificate with its private key.</param>
    /// <param name="timestampUrl">An RFC 3161 service, or null for none.</param>
    /// <param name="http">The client for the timestamp request, or null for a default one.</param>
    /// <param name="ct">Cancels the timestamp request.</param>
    /// <exception cref="CliException"><c>already_signed</c>, <c>bad_package</c>, <c>timestamp_failed</c>.</exception>
    internal static async Task SignAsync(string file, X509Certificate2 cert, string? timestampUrl, HttpClient? http = null, CancellationToken ct = default)
    {
        var info = ReadZip(file);
        if (info.Entries.Any(e => e.Name == SignatureName))
        {
            throw new CliException("already_signed", $"'{file}' already has a signature.", 2);
        }

        var digest = DigestBlob(file, info);
        var p7 = await BuildSignature(digest, cert, timestampUrl, http, ct).ConfigureAwait(false);
        var part = new byte[4 + p7.Length];
        "PKCX"u8.CopyTo(part);
        p7.CopyTo(part, 4);
        Append(file, info, part);
    }

    /// <summary>The Authenticode digest: <c>APPX</c> then the tagged SHA-256 hashes of the file records, the central directory, the content types and the block map.</summary>
    internal static byte[] DigestBlob(string file, ZipInfo info)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        var blob = new List<byte>();
        blob.AddRange("APPX"u8.ToArray());
        void Add(string tag, byte[] hash)
        {
            blob.AddRange(Encoding.ASCII.GetBytes(tag));
            blob.AddRange(hash);
        }

        using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            fs.Position = 0;
            Feed(fs, sha, info.CentralOffset);
            Add("AXPC", sha.GetHashAndReset());
            fs.Position = info.CentralOffset;
            Feed(fs, sha, info.CentralSize);
            // The directory is hashed together with its end records in the 64-bit form Windows rebuilds when it verifies, with the
            // counts and offsets the package has without the signature part. Hashing the plain 32-bit end record fails verification.
            sha.AppendData(Zip64Trailer(info.Count, info.CentralSize, info.CentralOffset));
            Add("AXCD", sha.GetHashAndReset());
        }

        Add("AXCT", SHA256.HashData(info.Read(fs, "[Content_Types].xml")));
        Add("AXBM", SHA256.HashData(info.Read(fs, "AppxBlockMap.xml")));
        return [.. blob];
    }

    /// <summary>The zip64 end-of-directory record, its locator and the end record whose fields are all "see zip64" values, for a directory at <paramref name="offset"/>.</summary>
    internal static byte[] Zip64Trailer(int count, long size, long offset)
    {
        var b = new byte[56 + 20 + 22];
        BinaryPrimitives.WriteUInt32LittleEndian(b, 0x06064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(4), 44);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(12), 45);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(14), 45);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(24), (ulong)count);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(32), (ulong)count);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(40), (ulong)size);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(48), (ulong)offset);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(56), 0x07064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(64), (ulong)(offset + size));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(72), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(76), 0x06054b50);
        b.AsSpan(84, 12).Fill(0xFF);
        return b;
    }

    private static void Feed(Stream s, IncrementalHash hash, long count)
    {
        var buffer = new byte[81920];
        while (count > 0)
        {
            var n = s.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
            if (n == 0)
            {
                throw new CliException("bad_package", "The package ended early.", 1);
            }

            hash.AppendData(buffer, 0, n);
            count -= n;
        }
    }

    /// <summary>The PKCS #7 SignedData (as a DER ContentInfo) over <paramref name="digest"/>.</summary>
    internal static async Task<byte[]> BuildSignature(byte[] digest, X509Certificate2 cert, string? timestampUrl, HttpClient? http, CancellationToken ct)
    {
        // SpcIndirectDataContent: what is signed (the package format's SIP data) and the digest of the package.
        var content = new AsnWriter(AsnEncodingRules.DER);
        using (content.PushSequence())
        {
            using (content.PushSequence())
            {
                content.WriteObjectIdentifier(OidSpcSipInfo);
                using (content.PushSequence())
                {
                    content.WriteInteger(0x01010000);
                    content.WriteOctetString(SipGuid);
                    for (var i = 0; i < 5; i++)
                    {
                        content.WriteInteger(0);
                    }
                }
            }

            using (content.PushSequence())
            {
                WriteSha256(content);
                content.WriteOctetString(digest);
            }
        }

        var contentDer = content.Encode();
        // CMS hashes the content without its own tag and length.
        var contentHash = SHA256.HashData(new AsnReader(contentDer, AsnEncodingRules.DER).PeekContentBytes().Span);

        var attrs = new AsnWriter(AsnEncodingRules.DER);
        using (attrs.PushSetOf())
        {
            WriteAttribute(attrs, OidContentType, w => w.WriteObjectIdentifier(OidSpcIndirectData));
            WriteAttribute(attrs, OidSpcOpusInfo, w =>
            {
                using (w.PushSequence())
                {
                }
            });
            WriteAttribute(attrs, OidMessageDigest, w => w.WriteOctetString(contentHash));
        }

        var attrsDer = attrs.Encode();
        var (signature, algorithm) = Sign(cert, attrsDer);

        byte[]? token = null;
        if (timestampUrl is not null)
        {
            token = await Timestamp(timestampUrl, SHA256.HashData(signature), http, ct).ConfigureAwait(false);
        }

        var signer = new AsnWriter(AsnEncodingRules.DER);
        using (signer.PushSequence())
        {
            signer.WriteInteger(1);
            using (signer.PushSequence())
            {
                signer.WriteEncodedValue(cert.IssuerName.RawData);
                signer.WriteIntegerUnsigned(cert.SerialNumberBytes.Span);
            }

            WriteSha256(signer);
            // [0] IMPLICIT signedAttrs: the same bytes as the SET that was signed, under another tag.
            var implicitAttrs = (byte[])attrsDer.Clone();
            implicitAttrs[0] = 0xA0;
            signer.WriteEncodedValue(implicitAttrs);
            using (signer.PushSequence())
            {
                signer.WriteObjectIdentifier(algorithm);
                if (algorithm == OidRsa)
                {
                    signer.WriteNull();
                }
            }

            signer.WriteOctetString(signature);
            if (token is not null)
            {
                using (signer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 1)))
                {
                    using (signer.PushSequence())
                    {
                        signer.WriteObjectIdentifier(OidRfc3161CounterSignature);
                        using (signer.PushSetOf())
                        {
                            signer.WriteEncodedValue(token);
                        }
                    }
                }
            }
        }

        var w = new AsnWriter(AsnEncodingRules.DER);
        using (w.PushSequence())
        {
            w.WriteObjectIdentifier(OidSignedData);
            using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            {
                using (w.PushSequence())
                {
                    w.WriteInteger(1);
                    using (w.PushSetOf())
                    {
                        WriteSha256(w);
                    }

                    using (w.PushSequence())
                    {
                        w.WriteObjectIdentifier(OidSpcIndirectData);
                        using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
                        {
                            w.WriteEncodedValue(contentDer);
                        }
                    }

                    using (w.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0)))
                    {
                        foreach (var c in ChainFor(cert))
                        {
                            w.WriteEncodedValue(c.RawData);
                        }
                    }

                    using (w.PushSetOf())
                    {
                        w.WriteEncodedValue(signer.Encode());
                    }
                }
            }
        }

        return w.Encode();
    }

    private static void WriteSha256(AsnWriter w)
    {
        using (w.PushSequence())
        {
            w.WriteObjectIdentifier(OidSha256);
            w.WriteNull();
        }
    }

    private static void WriteAttribute(AsnWriter w, string oid, Action<AsnWriter> value)
    {
        using (w.PushSequence())
        {
            w.WriteObjectIdentifier(oid);
            using (w.PushSetOf())
            {
                value(w);
            }
        }
    }

    // The leaf, then the issuers that can be found without the network, leaving out a self-signed root (the verifier supplies trusted roots).
    internal static List<X509Certificate2> ChainFor(X509Certificate2 cert)
    {
        var list = new List<X509Certificate2> { cert };
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
        chain.Build(cert);
        foreach (var element in chain.ChainElements.Skip(1))
        {
            if (element.Certificate.SubjectName.RawData.AsSpan().SequenceEqual(element.Certificate.IssuerName.RawData))
            {
                break;
            }

            list.Add(element.Certificate);
        }

        return list;
    }

    internal static (byte[] Signature, string Algorithm) Sign(X509Certificate2 cert, byte[] data)
    {
        if (cert.GetRSAPrivateKey() is { } rsa)
        {
            using (rsa)
            {
                return (rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), OidRsa);
            }
        }

        if (cert.GetECDsaPrivateKey() is { } ecdsa)
        {
            using (ecdsa)
            {
                return (ecdsa.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence), OidEcdsaSha256);
            }
        }

        throw new CliException("cert_no_key", $"The certificate '{cert.Subject}' has a key type the signer does not support (RSA and ECDSA are supported).", 2);
    }

    // RFC 3161: POST a TimeStampReq over the hash of the signature, take the TimeStampToken out of the TimeStampResp.
    private static async Task<byte[]> Timestamp(string url, byte[] hash, HttpClient? http, CancellationToken ct)
    {
        var req = new AsnWriter(AsnEncodingRules.DER);
        using (req.PushSequence())
        {
            req.WriteInteger(1);
            using (req.PushSequence())
            {
                WriteSha256(req);
                req.WriteOctetString(hash);
            }

            req.WriteInteger(new System.Numerics.BigInteger(RandomNumberGenerator.GetBytes(8), isUnsigned: true, isBigEndian: true));
            req.WriteBoolean(true);
        }

        var own = http is null;
        http ??= new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        try
        {
            using var content = new ByteArrayContent(req.Encode());
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/timestamp-query");
            using var response = await http.PostAsync(url, content, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new CliException("timestamp_failed", $"The timestamp service {url} answered {(int)response.StatusCode}.", 1);
            }

            return ParseTimestampResponse(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false), url);
        }
        catch (HttpRequestException ex)
        {
            throw new CliException("timestamp_failed", $"The timestamp service {url} could not be reached: {ex.Message}", 1);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new CliException("timestamp_failed", $"The timestamp service {url} did not answer in 30 seconds.", 1);
        }
        finally
        {
            if (own)
            {
                http.Dispose();
            }
        }
    }

    /// <summary>The TimeStampToken inside a TimeStampResp, once the status says it was granted.</summary>
    internal static byte[] ParseTimestampResponse(byte[] response, string url)
    {
        try
        {
            var outer = new AsnReader(response, AsnEncodingRules.DER).ReadSequence();
            var status = outer.ReadSequence();
            var code = (int)status.ReadInteger();
            if (code is not (0 or 1))
            {
                throw new CliException("timestamp_failed", $"The timestamp service {url} refused the request (status {code.ToString(CultureInfo.InvariantCulture)}).", 1);
            }

            return outer.ReadEncodedValue().ToArray();
        }
        catch (Exception ex) when (ex is AsnContentException or InvalidOperationException or OverflowException)
        {
            throw new CliException("timestamp_failed", $"The timestamp service {url} answered something that is not an RFC 3161 response.", 1);
        }
    }

    /// <summary>The entries of a package written by <see cref="MsixPackage"/> and where its central directory sits.</summary>
    internal sealed record ZipInfo(long CentralOffset, long CentralSize, int Count, List<ZipEntryInfo> Entries)
    {
        internal byte[] Read(Stream s, string name)
        {
            var e = Entries.FirstOrDefault(x => x.Name == name) ?? throw new CliException("bad_package", $"The package has no '{name}'.", 1);
            var header = new byte[30];
            s.Position = e.Offset;
            s.ReadExactly(header);
            var skip = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(26)) + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28));
            s.Position = e.Offset + 30 + skip;
            var data = new byte[e.Size];
            s.ReadExactly(data);
            return data;
        }
    }

    /// <summary>One central directory record.</summary>
    internal sealed record ZipEntryInfo(string Name, long Offset, long Size);

    /// <summary>Reads the central directory of a stored, 32-bit zip.</summary>
    internal static ZipInfo ReadZip(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (fs.Length < 22)
        {
            throw new CliException("bad_package", $"'{file}' is not a package.", 1);
        }

        var eocd = new byte[22];
        fs.Position = fs.Length - 22;
        fs.ReadExactly(eocd);
        if (BinaryPrimitives.ReadUInt32LittleEndian(eocd) != 0x06054b50 || BinaryPrimitives.ReadUInt16LittleEndian(eocd.AsSpan(20)) != 0)
        {
            throw new CliException("bad_package", $"'{file}' was not written by oneapp package (no plain end-of-directory record).", 1);
        }

        var count = BinaryPrimitives.ReadUInt16LittleEndian(eocd.AsSpan(10));
        var size = BinaryPrimitives.ReadUInt32LittleEndian(eocd.AsSpan(12));
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(eocd.AsSpan(16));
        if (offset == uint.MaxValue)
        {
            throw new CliException("already_signed", $"'{file}' is already signed (or is a 64-bit zip, which package signing here does not handle).", 2);
        }

        if (checked((long)offset + size) != fs.Length - 22)
        {
            throw new CliException("bad_package", $"'{file}' has an unexpected central directory.", 1);
        }

        var cd = new byte[size];
        fs.Position = offset;
        fs.ReadExactly(cd);
        var entries = new List<ZipEntryInfo>();
        var at = 0;
        for (var i = 0; i < count; i++)
        {
            if (at + 46 > cd.Length || BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(at)) != 0x02014b50)
            {
                throw new CliException("bad_package", $"'{file}' has a damaged central directory.", 1);
            }

            var method = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(at + 10));
            var entrySize = BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(at + 24));
            var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(at + 28));
            var extra = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(at + 30));
            var comment = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(at + 32));
            var local = BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(at + 42));
            if (method != 0 || at + 46 + nameLength + extra + comment > cd.Length)
            {
                throw new CliException("bad_package", $"'{file}' has compressed or damaged entries; only packages written by oneapp package can be signed here.", 1);
            }

            entries.Add(new ZipEntryInfo(Encoding.UTF8.GetString(cd, at + 46, nameLength), local, entrySize));
            at += 46 + nameLength + extra + comment;
        }

        return new ZipInfo(offset, size, count, entries);
    }

    // Replaces the central directory with the signature part, a new central directory that lists it, and the end record.
    private static void Append(string file, ZipInfo info, byte[] part)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var cd = new byte[info.CentralSize];
        fs.Position = info.CentralOffset;
        fs.ReadExactly(cd);
        var nameBytes = Encoding.UTF8.GetBytes(SignatureName);
        var crc = StoredZip.Crc32(part);
        var localOffset = (uint)info.CentralOffset;

        // The signature part is stored deflated: Windows rejects a package whose signature entry is stored.
        byte[] packed;
        using (var ms = new MemoryStream())
        {
            using (var deflate = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            {
                deflate.Write(part);
            }

            packed = ms.ToArray();
        }

        var local = new byte[30];
        // Same time stamp as the other entries.
        var time = cd.AsSpan(12, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(local, 0x04034b50);
        BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(4), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(8), 8);
        time.CopyTo(local.AsSpan(10));
        BinaryPrimitives.WriteUInt32LittleEndian(local.AsSpan(14), crc);
        BinaryPrimitives.WriteUInt32LittleEndian(local.AsSpan(18), (uint)packed.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(local.AsSpan(22), (uint)part.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(local.AsSpan(26), (ushort)nameBytes.Length);

        var record = new byte[46];
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x02014b50);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), 45);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(6), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(10), 8);
        time.CopyTo(record.AsSpan(12));
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(16), crc);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(20), (uint)packed.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(24), (uint)part.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(28), (ushort)nameBytes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(42), localOffset);

        fs.Position = info.CentralOffset;
        fs.Write(local);
        fs.Write(nameBytes);
        fs.Write(packed);
        var newCdStart = (uint)fs.Position;
        fs.Write(cd);
        fs.Write(record);
        fs.Write(nameBytes);
        var newCdSize = (uint)fs.Position - newCdStart;

        fs.Write(Zip64Trailer(info.Count + 1, newCdSize, newCdStart));
        fs.SetLength(fs.Position);
    }
}
