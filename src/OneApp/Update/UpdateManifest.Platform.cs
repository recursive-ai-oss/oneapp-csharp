using OnePlatform.Security;

namespace OneApp.Update;

public static partial class UpdateManifest
{
    // The platform layer uses the runtime's ECDSA where there is one and the system's java.security on Android, where the runtime's classes end the process.
    private static partial bool VerifyEcdsa(byte[] publicKeySpki, byte[] data, byte[] signature) =>
        PlatformCrypto.EcdsaP256Verify(publicKeySpki, data, signature, PlatformHashAlgorithm.Sha256, PlatformEcdsaSignatureFormat.Ieee);
}
