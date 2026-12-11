using System.Security.Cryptography;
using System.Text;
using OneApp.Internal;
using OnePdf;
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
    public void AesMatchesTheStandardVectorsAndRoundTrips()
    {
        // NIST SP 800-38A F.2.1 (CBC-AES128) first block and F.1.1 (ECB-AES128) first block.
        var key = Convert.FromHexString("2B7E151628AED2A6ABF7158809CF4F3C");
        var iv = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");
        var plain = Convert.FromHexString("6BC1BEE22E409F96E93D7E117393172A");
        Assert.Equal("7649ABAC8119B246CEE98E9B12E9197D", Convert.ToHexString(Provider.AesCbcEncrypt(key, iv, plain)));
        Assert.Equal("3AD77BB40D7A3660A89ECAF32466EF97", Convert.ToHexString(Provider.AesEcbEncrypt(key, plain)));

        var key256 = new byte[32];
        Provider.FillRandom(key256);
        var data = new byte[64];
        Provider.FillRandom(data);
        Assert.Equal(data, Provider.AesCbcDecrypt(key256, iv, Provider.AesCbcEncrypt(key256, iv, data)));
        Assert.Equal(data, Provider.AesEcbDecrypt(key256, Provider.AesEcbEncrypt(key256, data)));
    }

    [Fact]
    public void CertificatesAndUnknownHashesAreTypedErrors()
    {
        Assert.False(Provider.SupportsCertificates);
        Assert.True(Provider.SupportsPublicKeySignatures);
        Assert.Throws<PdfCryptoUnavailableException>(() => Provider.ComputeHash(HashAlgorithmName.MD5, new byte[16]));
    }

    [Theory]
    [InlineData(PdfRsaPadding.Pkcs1)]
    [InlineData(PdfRsaPadding.Pss)]
    public void RsaSignaturesVerifyAndTamperedDataDoesNot(PdfRsaPadding padding)
    {
        using var rsa = RSA.Create(2048);
        var data = "signed bytes"u8.ToArray();
        var signature = Provider.RsaSign(rsa.ExportPkcs8PrivateKey(), HashAlgorithmName.SHA256, data, padding);
        var spki = rsa.ExportSubjectPublicKeyInfo();
        Assert.True(Provider.RsaVerify(spki, HashAlgorithmName.SHA256, data, signature, padding));
        Assert.True(rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, padding == PdfRsaPadding.Pss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1));
        Assert.False(Provider.RsaVerify(spki, HashAlgorithmName.SHA256, "other"u8, signature, padding));
        Assert.False(Provider.RsaVerify(spki, HashAlgorithmName.SHA256, data, signature.AsSpan(0, 10), padding));
        Assert.False(Provider.RsaVerify([1, 2, 3], HashAlgorithmName.SHA256, data, signature, padding));
    }

    [Fact]
    public void EcSignaturesAreDerAndVerifyOnP256ButOtherCurvesAreTypedErrors()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var data = "signed bytes"u8.ToArray();
        var signature = Provider.EcdsaSign(ec.ExportPkcs8PrivateKey(), HashAlgorithmName.SHA256, data);
        Assert.Equal(0x30, signature[0]);
        Assert.True(ec.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        Assert.True(Provider.EcdsaVerify(ec.ExportSubjectPublicKeyInfo(), HashAlgorithmName.SHA256, data, signature));
        Assert.False(Provider.EcdsaVerify(ec.ExportSubjectPublicKeyInfo(), HashAlgorithmName.SHA256, "other"u8, signature));

        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        Assert.Throws<PdfCryptoUnavailableException>(() => Provider.EcdsaSign(p384.ExportPkcs8PrivateKey(), HashAlgorithmName.SHA384, data));
        Assert.Throws<PdfCryptoUnavailableException>(() => Provider.EcdsaVerify(p384.ExportSubjectPublicKeyInfo(), HashAlgorithmName.SHA384, data, signature));
        Assert.Throws<PdfCryptoUnavailableException>(() => Provider.RsaSign([], HashAlgorithmName.SHA1, data, PdfRsaPadding.Pkcs1));
    }
}
