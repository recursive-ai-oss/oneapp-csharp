using System.Security.Cryptography;

namespace OneApp.Update;

public static partial class UpdateManifest
{
    private static partial bool VerifyEcdsa(byte[] publicKeySpki, byte[] data, byte[] signature)
    {
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKeySpki, out _);
        return key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }
}
