using System.Security.Cryptography;
using OnePdf;
using OnePdf.Security;
using OnePlatform.Security;

namespace OneApp.Internal;

/// <summary>
/// What OnePdf uses for hashes and random bytes where the runtime's cryptography cannot be used (an Android NativeAOT app, where the first
/// <c>System.Security.Cryptography</c> call ends the process). Hashes, random numbers and AES go through <see cref="PlatformCrypto"/>, so encrypted
/// documents open and save. Signing and signature checks use the platform's RSA (PKCS#1 and PSS) and ECDSA P-256; the runtime's X.509 classes are not
/// offered, so certificates are read by the PDF library itself and the chain is reported as unknown.
/// </summary>
internal sealed class PlatformPdfCrypto : PdfCryptoProvider
{
    private static int s_installed;

    /// <summary>Makes OnePdf use the platform's primitives when this process is an Android app that has them. Any thread; a second call does nothing.</summary>
    public static void InstallIfNeeded()
    {
        if (OnePlatform.RunningOn.Android && PlatformCrypto.IsAvailable && Interlocked.Exchange(ref s_installed, 1) == 0)
        {
            Current = new PlatformPdfCrypto();
        }
    }

    /// <inheritdoc />
    public override bool SupportsCertificates => false;

    /// <inheritdoc />
    public override bool SupportsPublicKeySignatures => true;

    /// <inheritdoc />
    public override bool RsaVerify(ReadOnlySpan<byte> publicKeySpki, HashAlgorithmName hash, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, PdfRsaPadding padding)
    {
        var digest = SignatureHash(hash);
        try
        {
            return PlatformCrypto.RsaVerify(publicKeySpki, data, signature, MapPadding(padding), digest);
        }
        catch (CryptographicException)
        {
            // A key or signature that cannot be read is a signature that does not verify.
            return false;
        }
    }

    /// <inheritdoc />
    public override bool EcdsaVerify(ReadOnlySpan<byte> publicKeySpki, HashAlgorithmName hash, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        var digest = SignatureHash(hash);
        RequireP256(publicKeySpki);
        try
        {
            return PlatformCrypto.EcdsaP256Verify(publicKeySpki, data, signature, digest, PlatformEcdsaSignatureFormat.Der);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public override byte[] RsaSign(ReadOnlySpan<byte> privateKeyPkcs8, HashAlgorithmName hash, ReadOnlySpan<byte> data, PdfRsaPadding padding) =>
        PlatformCrypto.RsaSign(privateKeyPkcs8, data, MapPadding(padding), SignatureHash(hash));

    /// <inheritdoc />
    public override byte[] EcdsaSign(ReadOnlySpan<byte> privateKeyPkcs8, HashAlgorithmName hash, ReadOnlySpan<byte> data)
    {
        var digest = SignatureHash(hash);
        RequireP256(privateKeyPkcs8);
        return PlatformCrypto.EcdsaP256Sign(privateKeyPkcs8, data, digest, PlatformEcdsaSignatureFormat.Der);
    }

    /// <inheritdoc />
    public override byte[] ComputeHash(HashAlgorithmName algorithm, ReadOnlySpan<byte> data) => PlatformCrypto.Hash(Map(algorithm), data);

    /// <inheritdoc />
    public override PdfIncrementalHash CreateIncrementalHash(HashAlgorithmName algorithm) => new Incremental(Map(algorithm));

    /// <inheritdoc />
    public override void FillRandom(Span<byte> destination) => PlatformCrypto.Fill(destination);

    /// <inheritdoc />
    public override byte[] AesCbcEncrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> data) =>
        PlatformCrypto.AesEncrypt(PlatformAesMode.Cbc, PlatformAesPadding.None, key, iv, data);

    /// <inheritdoc />
    public override byte[] AesCbcDecrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> data) =>
        PlatformCrypto.AesDecrypt(PlatformAesMode.Cbc, PlatformAesPadding.None, key, iv, data);

    /// <inheritdoc />
    public override byte[] AesEcbEncrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data) =>
        PlatformCrypto.AesEncrypt(PlatformAesMode.Ecb, PlatformAesPadding.None, key, default, data);

    /// <inheritdoc />
    public override byte[] AesEcbDecrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data) =>
        PlatformCrypto.AesDecrypt(PlatformAesMode.Ecb, PlatformAesPadding.None, key, default, data);

    private static PlatformRsaPadding MapPadding(PdfRsaPadding padding) => padding == PdfRsaPadding.Pss ? PlatformRsaPadding.Pss : PlatformRsaPadding.Pkcs1;

    private static PlatformHashAlgorithm SignatureHash(HashAlgorithmName name) =>
        name == HashAlgorithmName.SHA256 || name == HashAlgorithmName.SHA384 || name == HashAlgorithmName.SHA512
            ? Map(name)
            : throw new PdfCryptoUnavailableException("Signatures with " + name.Name + " are not available on this system.");

    // The platform offers P-256 only. A key names its curve by an object identifier (RFC 5480), so a key for another curve is recognised by the
    // identifier it carries and refused with the typed error instead of failing inside the platform.
    private static readonly byte[] s_p256 = [0x06, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07];

    private static void RequireP256(ReadOnlySpan<byte> keyDer)
    {
        if (keyDer.IndexOf(s_p256) < 0)
        {
            throw new PdfCryptoUnavailableException("This system signs and verifies with the P-256 curve only.");
        }
    }

    private static PlatformHashAlgorithm Map(HashAlgorithmName name) =>
        name == HashAlgorithmName.SHA1 ? PlatformHashAlgorithm.Sha1
        : name == HashAlgorithmName.SHA256 ? PlatformHashAlgorithm.Sha256
        : name == HashAlgorithmName.SHA384 ? PlatformHashAlgorithm.Sha384
        : name == HashAlgorithmName.SHA512 ? PlatformHashAlgorithm.Sha512
        : throw new PdfCryptoUnavailableException("The hash " + name.Name + " is not available on this system.");

    private sealed class Incremental(PlatformHashAlgorithm algorithm) : PdfIncrementalHash
    {
        private PlatformHash _hash = PlatformCrypto.CreateHash(algorithm);

        public override void Append(ReadOnlySpan<byte> data) => _hash.Append(data);

        public override byte[] GetHashAndReset()
        {
            var value = _hash.Finish();
            _hash = PlatformCrypto.CreateHash(algorithm);
            return value;
        }

        public override void Dispose() => _hash.Dispose();
    }
}
