using System.Text.Json;

namespace OneApp.Cli;

/// <summary>Apple's notary service credentials: an App Store Connect API key, as <c>notarytool</c> takes them.</summary>
/// <param name="KeyFile">The private key file (<c>AuthKey_XXXX.p8</c>).</param>
/// <param name="KeyId">The key's id.</param>
/// <param name="IssuerId">The issuer id of the team the key belongs to.</param>
internal sealed record NotarySettings(string KeyFile, string KeyId, string IssuerId);

/// <summary>What macOS signing is set up to do.</summary>
/// <param name="Identity">A <c>codesign</c> identity, or <see cref="MacSigning.AdHoc"/> when none is configured.</param>
/// <param name="Notary">The notary credentials, or null when notarization is not configured (or switched off with <c>--no-notarize</c>).</param>
internal sealed record MacSigningSettings(string Identity, NotarySettings? Notary);

/// <summary>Microsoft's cloud signing service: the account's endpoint, the account and the certificate profile, signed through <c>signtool</c> and the service's client library.</summary>
/// <param name="Endpoint">The regional endpoint, such as <c>https://eus.codesigning.azure.net</c>.</param>
/// <param name="Account">The code-signing account name.</param>
/// <param name="Profile">The certificate profile name.</param>
/// <param name="Signtool">The path of <c>signtool.exe</c>, or null to look for it.</param>
/// <param name="Dlib">The path of the service's <c>Azure.CodeSigning.Dlib.dll</c>, or null to look for it.</param>
internal sealed record CloudSigningSettings(string Endpoint, string Account, string Profile, string? Signtool, string? Dlib);

/// <summary>What Windows package signing is set up to do. One of <paramref name="CertificateFile"/>, <paramref name="Thumbprint"/> and <paramref name="Cloud"/> is set.</summary>
/// <param name="CertificateFile">A .pfx file, or null.</param>
/// <param name="Password">The .pfx password (empty when the file has none).</param>
/// <param name="Thumbprint">The thumbprint of a certificate with a private key in the current user's or the computer's store, or null.</param>
/// <param name="TimestampUrl">An RFC 3161 timestamp service, or null for no timestamp (the cloud service's own is then used).</param>
/// <param name="Cloud">The cloud signing service, or null.</param>
internal sealed record WindowsSigningSettings(string? CertificateFile, string Password, string? Thumbprint, string? TimestampUrl, CloudSigningSettings? Cloud = null);

/// <summary>
/// Reads the signing setup a developer configures once. Each setting comes from, in order: a command-line flag, an environment variable, a
/// project property, then the per-user file <c>signing.json</c> in the <c>oneapp</c> folder of the user's configuration folder
/// (<c>~/.config/oneapp</c>, <c>~/Library/Application Support/oneapp</c> or <c>%APPDATA%\oneapp</c>; <c>ONEAPP_SIGNING_CONFIG</c> names another file).
/// </summary>
/// <remarks>
/// Secrets (the .pfx password) come from the environment or the per-user file only, never from a project file that is checked in. Paths in a
/// project property are relative to the project; paths in the per-user file are relative to that file.
/// </remarks>
internal sealed class SigningConfig
{
    private readonly CliArgs _args;
    private readonly Func<string, string?> _env;
    private readonly IReadOnlyDictionary<string, string> _project;
    private readonly string _projectDir;
    private readonly JsonElement? _file;
    private readonly string _fileDir;

    /// <summary>The MSBuild properties the settings read from the project.</summary>
    internal static readonly string[] ProjectProperties = ["OneAppIosIdentity", "OneAppSignIdentity", "OneAppCertificate", "OneAppCertificateThumbprint", "OneAppTimestampUrl"];

    /// <param name="args">The command line.</param>
    /// <param name="env">Reads an environment variable (null when unset).</param>
    /// <param name="project">The project's evaluated properties (see <see cref="ProjectProperties"/>).</param>
    /// <param name="projectDir">The project's folder.</param>
    /// <param name="configFile">The per-user file's text, or null when there is none.</param>
    /// <param name="configFilePath">Where that text came from, for messages and relative paths.</param>
    internal SigningConfig(CliArgs args, Func<string, string?> env, IReadOnlyDictionary<string, string> project, string projectDir, string? configFile, string configFilePath)
    {
        _args = args;
        _env = env;
        _project = project;
        _projectDir = projectDir;
        _fileDir = Path.GetDirectoryName(Path.GetFullPath(configFilePath)) ?? ".";
        if (configFile is not null)
        {
            try
            {
                var doc = JsonDocument.Parse(configFile, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new JsonException("the top level is not an object");
                }

                _file = doc.RootElement.Clone();
            }
            catch (JsonException ex)
            {
                throw new CliException("bad_signing_config", $"{configFilePath} is not valid: {ex.Message} Expected an object such as {{\"windows\": {{\"certificate\": \"cert.pfx\"}}}} (docs/packaging.md).", 2);
            }
        }
    }

    /// <summary>Reads the environment, the project's folder and the per-user file the way a command does.</summary>
    internal static SigningConfig ForCommand(CliArgs args, IReadOnlyDictionary<string, string> project, string projectDir)
    {
        var path = DefaultConfigPath();
        string? text = null;
        var explicitPath = Environment.GetEnvironmentVariable("ONEAPP_SIGNING_CONFIG");
        if (File.Exists(path))
        {
            text = File.ReadAllText(path);
        }
        else if (!string.IsNullOrEmpty(explicitPath))
        {
            throw new CliException("signing_config_missing", $"ONEAPP_SIGNING_CONFIG names '{path}', which does not exist.", 2);
        }

        return new SigningConfig(args, Environment.GetEnvironmentVariable, project, projectDir, text, path);
    }

    /// <summary>The per-user file's location.</summary>
    internal static string DefaultConfigPath()
    {
        if (Environment.GetEnvironmentVariable("ONEAPP_SIGNING_CONFIG") is { Length: > 0 } fromEnv)
        {
            return Path.GetFullPath(fromEnv);
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "oneapp", "signing.json");
    }

    private string? FromFile(string key) =>
        _file is { } f && f.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private string? Env(string name) => _env(name) is { Length: > 0 } v ? v : null;

    private string? Project(string name) => _project.TryGetValue(name, out var v) && v.Length > 0 ? v : null;

    private string? FilePath(string key) => FromFile(key) is { } p ? Path.GetFullPath(Path.Combine(_fileDir, p)) : null;

    private string? ProjectPath(string name) => Project(name) is { } p ? Path.GetFullPath(Path.Combine(_projectDir, p)) : null;

    /// <summary>The macOS identity and notary credentials. Throws a typed error naming what is missing when notarization is half set up.</summary>
    internal MacSigningSettings Mac()
    {
        var identity = _args.Option("identity") ?? Env("ONEAPP_SIGN_IDENTITY") ?? Project("OneAppSignIdentity") ?? FromFile("identity") ?? MacSigning.AdHoc;
        if (_args.Flag("no-notarize"))
        {
            return new MacSigningSettings(identity, null);
        }

        var key = _args.Option("notary-key") is { } k ? Path.GetFullPath(k) : Env("ONEAPP_NOTARY_KEY") is { } ek ? Path.GetFullPath(ek) : FilePath("notaryKey");
        var keyId = _args.Option("notary-key-id") ?? Env("ONEAPP_NOTARY_KEY_ID") ?? FromFile("notaryKeyId");
        var issuer = _args.Option("notary-issuer") ?? Env("ONEAPP_NOTARY_ISSUER") ?? FromFile("notaryIssuer");
        if (key is null && keyId is null && issuer is null)
        {
            return new MacSigningSettings(identity, null);
        }

        var missing = new List<string>();
        if (key is null)
        {
            missing.Add("the API key file (--notary-key, ONEAPP_NOTARY_KEY or \"notaryKey\")");
        }

        if (keyId is null)
        {
            missing.Add("the key id (--notary-key-id, ONEAPP_NOTARY_KEY_ID or \"notaryKeyId\")");
        }

        if (issuer is null)
        {
            missing.Add("the issuer id (--notary-issuer, ONEAPP_NOTARY_ISSUER or \"notaryIssuer\")");
        }

        if (missing.Count > 0)
        {
            throw new CliException("notary_incomplete", "Notarization is half set up; missing " + string.Join(", ", missing) + ".", 2);
        }

        if (!File.Exists(key))
        {
            throw new CliException("notary_key_missing", $"The notary API key file '{key}' does not exist.", 2);
        }

        if (identity == MacSigning.AdHoc)
        {
            throw new CliException("notary_needs_identity", "Notarization needs a Developer ID Application identity; none is set. Pass --identity, or set ONEAPP_SIGN_IDENTITY or \"identity\" in the signing file.", 2);
        }

        return new MacSigningSettings(identity, new NotarySettings(key!, keyId!, issuer!));
    }

    /// <summary>
    /// The iOS signing choices: an identity (a name or SHA-1 in a keychain), a provisioning profile file and a folder of profiles to search. Each is
    /// optional; with none set, the profile is found in the folders Xcode keeps and the identity is the one that profile lists.
    /// </summary>
    internal IosSigningSettings Ios()
    {
        var identity = _args.Option("ios-identity") ?? Env("ONEAPP_IOS_IDENTITY") ?? Project("OneAppIosIdentity") ?? FromFile("iosIdentity");
        var profile = _args.Option("ios-profile") is { } p ? Path.GetFullPath(p) : Env("ONEAPP_IOS_PROFILE") is { } ep ? Path.GetFullPath(ep) : FilePath("iosProfile");
        var folder = Env("ONEAPP_IOS_PROFILES") is { } ef ? Path.GetFullPath(ef) : FilePath("iosProfiles");
        return new IosSigningSettings(identity, profile, folder);
    }

    /// <summary>The Windows certificate, or null when none is configured (the package is then left unsigned).</summary>
    internal WindowsSigningSettings? Windows()
    {
        var file = _args.Option("cert") is { } c ? Path.GetFullPath(c) : Env("ONEAPP_WINDOWS_CERT") is { } ec ? Path.GetFullPath(ec) : ProjectPath("OneAppCertificate") ?? FilePath("certificate");
        var thumb = _args.Option("cert-thumbprint") ?? Env("ONEAPP_WINDOWS_CERT_THUMBPRINT") ?? Project("OneAppCertificateThumbprint") ?? FromFile("thumbprint");
        var timestamp = _args.Option("timestamp-url") ?? Env("ONEAPP_TIMESTAMP_URL") ?? Project("OneAppTimestampUrl") ?? FromFile("timestampUrl");
        if (timestamp is not null && !(Uri.TryCreate(timestamp, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
        {
            throw new CliException("bad_timestamp_url", $"The timestamp service '{timestamp}' is not an http or https address, such as http://timestamp.digicert.com.", 2);
        }

        var cloud = Cloud();
        if (file is null && thumb is null && cloud is null)
        {
            return null;
        }

        if ((file is not null ? 1 : 0) + (thumb is not null ? 1 : 0) + (cloud is not null ? 1 : 0) > 1)
        {
            throw new CliException("cert_conflict", "More than one way to sign is configured; keep one: a certificate file (--cert / ONEAPP_WINDOWS_CERT / \"certificate\"), a store thumbprint (--cert-thumbprint / ONEAPP_WINDOWS_CERT_THUMBPRINT / \"thumbprint\") or the cloud service (--cloud-endpoint, --cloud-account, --cloud-profile).", 2);
        }

        if (thumb is not null)
        {
            thumb = thumb.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
            if (thumb.Length is not (40 or 64) || !thumb.All(Uri.IsHexDigit))
            {
                throw new CliException("bad_thumbprint", $"'{thumb}' is not a certificate thumbprint: expected 40 hexadecimal digits (SHA-1) or 64 (SHA-256).", 2);
            }
        }

        var password = Env("ONEAPP_WINDOWS_CERT_PASSWORD") ?? FromFile("password") ?? "";
        return new WindowsSigningSettings(file, password, thumb, timestamp, cloud);
    }

    // The cloud service needs its endpoint, account and profile together; none set means it is not in use.
    private CloudSigningSettings? Cloud()
    {
        var endpoint = _args.Option("cloud-endpoint") ?? Env("ONEAPP_CLOUD_SIGN_ENDPOINT") ?? FromFile("cloudEndpoint");
        var account = _args.Option("cloud-account") ?? Env("ONEAPP_CLOUD_SIGN_ACCOUNT") ?? FromFile("cloudAccount");
        var profile = _args.Option("cloud-profile") ?? Env("ONEAPP_CLOUD_SIGN_PROFILE") ?? FromFile("cloudProfile");
        if (endpoint is null && account is null && profile is null)
        {
            return null;
        }

        var missing = new List<string>();
        if (endpoint is null)
        {
            missing.Add("the endpoint (--cloud-endpoint, ONEAPP_CLOUD_SIGN_ENDPOINT or \"cloudEndpoint\")");
        }

        if (account is null)
        {
            missing.Add("the account name (--cloud-account, ONEAPP_CLOUD_SIGN_ACCOUNT or \"cloudAccount\")");
        }

        if (profile is null)
        {
            missing.Add("the certificate profile (--cloud-profile, ONEAPP_CLOUD_SIGN_PROFILE or \"cloudProfile\")");
        }

        if (missing.Count > 0)
        {
            throw new CliException("cloud_sign_incomplete", "Cloud signing is half set up; missing " + string.Join(", ", missing) + ".", 2);
        }

        if (!(Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme == "https"))
        {
            throw new CliException("bad_cloud_endpoint", $"The cloud signing endpoint '{endpoint}' is not an https address, such as https://eus.codesigning.azure.net.", 2);
        }

        var signtool = _args.Option("signtool") ?? Env("ONEAPP_SIGNTOOL") ?? FilePath("signtool");
        var dlib = _args.Option("cloud-dlib") ?? Env("ONEAPP_CLOUD_SIGN_DLIB") ?? FilePath("cloudDlib");
        return new CloudSigningSettings(endpoint!, account!, profile!, signtool, dlib);
    }

    /// <summary>
    /// The update-signing private key (PKCS#8 in base64), from <c>--update-key FILE</c>, <c>ONEAPP_UPDATE_KEY</c> (a file), <c>ONEAPP_UPDATE_KEY_DATA</c> (the key itself, for CI)
    /// or the signing file's <c>updateKey</c> (a file next to it); null when none is configured.
    /// </summary>
    internal string? UpdateKey()
    {
        if (Env("ONEAPP_UPDATE_KEY_DATA") is { } data && _args.Option("update-key") is null)
        {
            return data.Trim();
        }

        var file = _args.Option("update-key") is { } f ? Path.GetFullPath(f) : Env("ONEAPP_UPDATE_KEY") is { } e ? Path.GetFullPath(e) : FilePath("updateKey");
        if (file is null)
        {
            return null;
        }

        return File.Exists(file) ? File.ReadAllText(file).Trim() : throw new CliException("update_key_missing", $"The update key file '{file}' does not exist. Make one with 'oneapp update-key'.", 2);
    }

    /// <summary>The Android key store file chosen by flag, environment, project property or the signing file; null when none is.</summary>
    internal string? AndroidKeyStore() =>
        _args.Option("keystore") is { } k ? Path.GetFullPath(k) : Env("ONEAPP_ANDROID_KEYSTORE") is { } e ? Path.GetFullPath(e) : ProjectPath("OneAppAndroidKeystore") ?? FilePath("androidKeystore");

    /// <summary>The Android key store's password, from the environment or the signing file; never a flag.</summary>
    internal string? AndroidKeyStorePassword() => Env("ONEAPP_ANDROID_KEYSTORE_PASSWORD") ?? FromFile("androidPassword");
}

/// <summary>What <see cref="SigningConfig.Ios"/> found: nothing set means "work it out from the keychain and the installed profiles".</summary>
/// <param name="Identity">The signing identity's name or SHA-1, or null to pick the one the profile lists.</param>
/// <param name="ProfileFile">A provisioning profile to use, or null to search.</param>
/// <param name="ProfilesFolder">A folder of profiles to search before the ones Xcode keeps.</param>
internal sealed record IosSigningSettings(string? Identity, string? ProfileFile, string? ProfilesFolder);
