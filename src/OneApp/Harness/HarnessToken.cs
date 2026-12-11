namespace OneApp.Harness;

/// <summary>
/// The secret a TCP harness listener asks every connection for. Other apps on the same device or computer can reach a loopback port, so the
/// value must be unguessable.
/// </summary>
internal static class HarnessToken
{
    /// <summary>A new token: 48 lower-case hexadecimal characters, about 180 random bits.</summary>
    /// <remarks>
    /// The bytes come from <see cref="Guid.NewGuid"/>, which the runtime fills from the operating system's own random source
    /// (<c>getrandom</c>, <c>arc4random</c> or <c>BCryptGenRandom</c>). <c>System.Security.Cryptography.RandomNumberGenerator</c> is not used
    /// on purpose: on Linux-family systems it goes through the OpenSSL bindings, and an Android app (a <c>linux-bionic</c> NativeAOT library)
    /// has no OpenSSL, so the first call aborts the whole process.
    /// </remarks>
    internal static string Create() => (Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"))[..48];
}
