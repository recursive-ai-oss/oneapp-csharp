using System.Security.Cryptography;
using OnePdf.Security;
using OnePlatform.Security;

namespace OneApp.Internal;

/// <summary>
/// What OnePdf uses for hashes and random bytes where the runtime's cryptography cannot be used (an Android NativeAOT app, where the first
/// <c>System.Security.Cryptography</c> call ends the process). Hashes, random numbers and AES go through <see cref="PlatformCrypto"/>, so encrypted
/// documents open and save; certificates are not offered there yet, so signing fails with the typed error the PDF library documents for that case.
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
