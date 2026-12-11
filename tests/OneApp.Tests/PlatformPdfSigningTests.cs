using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using OneApp.Internal;
using OnePdf;
using OnePdf.Security;

namespace OneApp.Tests;

/// <summary>
/// Signing and checking a PDF the way a phone does it: the platform provider is the only cryptography OnePdf is given, certificates are read from
/// their bytes, and the chain is reported as unknown. The same path runs here over the class library's primitives, which the phone's system replaces.
/// </summary>
[Collection(nameof(PlatformPdfSigningTests))]
public sealed class PlatformPdfSigningTests
{
    private static byte[] BlankPdf()
    {
        using var empty = PdfDocument.CreateEmpty();
        using var stream = new MemoryStream();
        empty.InsertBlankPage(0, 200, 200);
        empty.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Sign(byte[] pdf, PdfSigningCredential credential, PdfSigningOptions options)
    {
        using var doc = PdfDocument.Open(pdf, new PdfOpenOptions { AllowEditing = true });
        using var stream = new MemoryStream();
        doc.Sign(stream, credential, options);
        return stream.ToArray();
    }

    private static PdfSignatureVerification Check(byte[] signed)
    {
        using var doc = PdfDocument.Open(signed);
        return Assert.Single(doc.VerifySignatures().Signatures);
    }

    private static void WithPlatformProvider(Action body)
    {
        var before = PdfCryptoProvider.Current;
        PdfCryptoProvider.Current = new PlatformPdfCrypto();
        try
        {
            body();
        }
        finally
        {
            PdfCryptoProvider.Current = before;
        }
    }

    public static TheoryData<string> Keys() => ["rsa-pkcs1", "rsa-pss", "ec-p256"];

    [Theory]
    [MemberData(nameof(Keys))]
    public void ASignedFileChecksOutWithAnUnknownChainAndATamperedOneDoesNot(string kind)
    {
        using AsymmetricAlgorithm key = kind.StartsWith("rsa", StringComparison.Ordinal) ? RSA.Create(2048) : ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = key is RSA rsa
            ? new CertificateRequest("CN=Phone signer", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            : new CertificateRequest("CN=Phone signer", (ECDsa)key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

        WithPlatformProvider(() =>
        {
            var credential = PdfSigningCredential.FromPkcs8(cert.RawData, key.ExportPkcs8PrivateKey());
            var original = BlankPdf();
            var signed = Sign(original, credential, new PdfSigningOptions { RsaPadding = kind == "rsa-pss" ? PdfRsaPadding.Pss : PdfRsaPadding.Pkcs1 });

            var good = Check(signed);
            Assert.Equal(PdfCheckStatus.Valid, good.Integrity);
            Assert.Equal(PdfCheckStatus.Valid, good.SignatureCheck);
            Assert.Equal(PdfChainStatus.Unknown, good.Chain);
            Assert.Equal(cert.RawData, good.SignerCertificateDer);

            // One byte inside the signed range, away from the signature's own placeholder.
            var tampered = (byte[])signed.Clone();
            var at = Array.IndexOf(tampered, (byte)'/', 40);
            tampered[at + 1] ^= 0x01;
            var bad = Check(tampered);
            Assert.NotEqual(PdfCheckStatus.Valid, bad.Integrity);
        });
    }

    [Fact]
    public void ACurveTheSystemLacksIsTheTypedError()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var request = new CertificateRequest("CN=Phone signer", key, HashAlgorithmName.SHA384);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        WithPlatformProvider(() =>
        {
            var credential = PdfSigningCredential.FromPkcs8(cert.RawData, key.ExportPkcs8PrivateKey());
            Assert.Throws<PdfCryptoUnavailableException>(() => Sign(BlankPdf(), credential, new PdfSigningOptions { Hash = HashAlgorithmName.SHA384 }));
        });
    }
}
