using System.Security.Cryptography;
using System.Text;
using OneApp.Internal;
using OnePdf.Security;

namespace OneApp.Tests;

/// <summary>What OnePdf is given on a phone: hashes and random bytes from the platform, and a typed error for what the platform does not offer yet.</summary>
public sealed class PlatformPdfCryptoTests
{
    private static readonly PlatformPdfCrypto Provider = new();

    [Fact]
    public void HashesMatchTheStandardVectors()
    {
        var abc = Encoding.ASCII.GetBytes("abc");
        Assert.Equal(Convert.ToHexString(SHA256.HashData(abc)), Convert.ToHexString(Provider.ComputeHash(HashAlgorithmName.SHA256, abc)));
        Assert.Equal("A9993E364706816ABA3E25717850C26C9CD0D89D", Convert.ToHexString(Provider.ComputeHash(HashAlgorithmName.SHA1, abc)));
        Assert.Equal(48, Provider.ComputeHash(HashAlgorithmName.SHA384, abc).Length);
        Assert.Equal(64, Provider.ComputeHash(HashAlgorithmName.SHA512, abc).Length);
    }

    [Fact]
    public void AnIncrementalHashEqualsTheWholeAndResetsAfterEachValue()
    {
        using var hash = Provider.CreateIncrementalHash(HashAlgorithmName.SHA256);
        hash.Append("ab"u8);
        hash.Append("c"u8);
        var first = hash.GetHashAndReset();
        Assert.Equal(Provider.ComputeHash(HashAlgorithmName.SHA256, "abc"u8), first);
        hash.Append("abc"u8);
        Assert.Equal(first, hash.GetHashAndReset());
    }

    [Fact]
    public void RandomBytesFillTheBufferAndDiffer()
    {
        var a = new byte[64];
        var b = new byte[64];
        Provider.FillRandom(a);
        Provider.FillRandom(b);
        Assert.NotEqual(a, b);
        Assert.Contains(a, x => x != 0);
    }

    [Fact]
    public void AesAndCertificatesAreTypedErrors()
    {
        var key = new byte[16];
        Assert.Throws<PdfCryptoUnavailableException>(() => Provider.AesCbcEncrypt(key, key, key));
        Assert.Throws<PdfCryptoUnavailableException>(() => Provider.AesEcbDecrypt(new byte[32], key));
        Assert.False(Provider.SupportsCertificates);
        Assert.Throws<PdfCryptoUnavailableException>(() => Provider.ComputeHash(HashAlgorithmName.MD5, key));
    }
}
