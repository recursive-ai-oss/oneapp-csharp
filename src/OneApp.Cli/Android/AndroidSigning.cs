namespace OneApp.Cli.Android;

/// <summary>Which key signs an Android package.</summary>
/// <param name="KeyStore">A PKCS#12 key store file, or null for the per-user development key.</param>
/// <param name="Password">The key store's password.</param>
internal sealed record AndroidSigningSettings(string? KeyStore, string Password)
{
    /// <summary>The per-user development key: made on first use, accepted by every device and emulator, refused by stores.</summary>
    public bool IsDebugKey => KeyStore is null;
}

/// <summary>Where the Android signing settings come from, in the order the desktop settings use: flag, environment, project property, per-user file.</summary>
internal static class AndroidSigning
{
    internal static readonly string[] ProjectProperties = ["OneAppAndroidKeystore"];

    /// <summary>The development key's file, in the per-user folder beside signing.json.</summary>
    internal static string DebugKeyPath() => Path.Combine(Path.GetDirectoryName(SigningConfig.DefaultConfigPath())!, "android-debug.p12");

    /// <summary>
    /// Reads the settings. A release key is chosen with <c>--keystore FILE</c>, ONEAPP_ANDROID_KEYSTORE, the project's
    /// <c>OneAppAndroidKeystore</c> or the signing file's <c>androidKeystore</c>; its password is in ONEAPP_ANDROID_KEYSTORE_PASSWORD or
    /// the signing file's <c>androidPassword</c> (never a flag, which shows in process lists). With none of them the development key signs.
    /// </summary>
    internal static AndroidSigningSettings Resolve(SigningConfig config, bool release)
    {
        var store = config.AndroidKeyStore();
        if (store is null)
        {
            if (release)
            {
                throw new CliException("android_release_key_missing",
                    "A release package needs your own signing key: pass --keystore FILE (a PKCS#12 file), or set ONEAPP_ANDROID_KEYSTORE, <OneAppAndroidKeystore> in the project or \"androidKeystore\" in the signing file, with the password in ONEAPP_ANDROID_KEYSTORE_PASSWORD. For a build to try on a device, add --debug-key.", 2);
            }

            return new AndroidSigningSettings(null, "android");
        }

        if (!File.Exists(store))
        {
            throw new CliException("keystore_missing", $"The key store '{store}' does not exist.", 2);
        }

        return new AndroidSigningSettings(store, config.AndroidKeyStorePassword() ?? "");
    }
}
