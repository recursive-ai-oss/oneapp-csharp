using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OneApp.Update;

/// <summary>Why an update step was refused or failed. Carried by <see cref="UpdateException.Error"/>.</summary>
public enum UpdateError
{
    /// <summary>The manifest could not be fetched (no network, a bad status, a timeout).</summary>
    Network,

    /// <summary>The manifest is not the signed envelope this library reads, or its contents are malformed.</summary>
    BadManifest,

    /// <summary>The signature does not match the manifest under the app's public key: the manifest was changed, or signed by another key.</summary>
    BadSignature,

    /// <summary>The app was built without a public key, so no manifest can be trusted.</summary>
    NoPublicKey,

    /// <summary>The manifest names another app than this one.</summary>
    WrongApp,

    /// <summary>The manifest's version is not newer than the running one (a downgrade or the same version) and was refused.</summary>
    Downgrade,

    /// <summary>The running version is older than the manifest's minimum version, so it cannot update in place.</summary>
    BelowMinimum,

    /// <summary>The manifest has no file for this system and processor.</summary>
    NoFileForThisSystem,

    /// <summary>The downloaded file's size or SHA-256 differs from the manifest. The file is deleted.</summary>
    DownloadMismatch,

    /// <summary>The download or the file it wrote failed.</summary>
    DownloadFailed,

    /// <summary>The state does not allow the call (for example applying before a download finished).</summary>
    WrongState,

    /// <summary>This installation is updated by something else (a package manager, a store, the host page); the message says what.</summary>
    ManagedElsewhere,

    /// <summary>The new version failed the install-time check (for example a different signing team on macOS). The running version is untouched.</summary>
    InstallRefused,

    /// <summary>Replacing the files failed. The running version is still installed and runnable.</summary>
    ApplyFailed,
}

/// <summary>An update step that was refused or failed, with the reason as a value.</summary>
public sealed class UpdateException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="error">The reason.</param>
    /// <param name="message">What happened and what to do, in plain words.</param>
    /// <param name="inner">The failure underneath, if any.</param>
    public UpdateException(UpdateError error, string message, Exception? inner = null) : base(message, inner) => Error = error;

    /// <summary>The reason.</summary>
    public UpdateError Error { get; }
}

/// <summary>One downloadable file of a release.</summary>
/// <param name="Target">What it installs over: <c>appimage</c>, <c>windows-folder</c> (a zip of the install folder), <c>macos-app</c> (a zip of the bundle) or <c>msix</c>.</param>
/// <param name="Arch">The processor: <c>x64</c> or <c>arm64</c>.</param>
/// <param name="Url">Where to fetch it: absolute, or relative to the manifest's own address.</param>
/// <param name="Size">Its length in bytes.</param>
/// <param name="Sha256">Its SHA-256, lower-case hex.</param>
public sealed record UpdateFile(string Target, string Arch, string Url, long Size, string Sha256);

/// <summary>The content of a signed update manifest: one release of one app.</summary>
/// <param name="App">The app id the release belongs to.</param>
/// <param name="Version">The release's version, dotted numbers with an optional <c>-pre</c> suffix.</param>
/// <param name="MinimumVersion">The oldest installed version that may update in place, or null for any.</param>
/// <param name="Published">When it was published, UTC, or null.</param>
/// <param name="Notes">Release notes in plain text, or null.</param>
/// <param name="Files">The files, one per system and processor.</param>
public sealed record UpdateRelease(string App, string Version, string? MinimumVersion, DateTimeOffset? Published, string? Notes, IReadOnlyList<UpdateFile> Files);

/// <summary>
/// The update manifest: a JSON envelope <c>{"schema":1,"payload":"base64","signature":"base64"}</c>. The payload is the release as UTF-8 JSON bytes, the
/// signature is ECDSA with P-256 and SHA-256 (IEEE P1363 form, 64 bytes) over exactly those bytes, so nothing depends on how the JSON is written out.
/// The public key is the SubjectPublicKeyInfo in base64 that the app is built with. Every parse is bounds-checked: a malformed manifest throws <see cref="UpdateException"/>.
/// </summary>
public static partial class UpdateManifest
{
    private const int MaxManifestBytes = 1 << 20;
    private const int MaxFiles = 64;

    /// <summary>Makes a new signing key pair.</summary>
    /// <returns>The private key as PKCS#8 and the public key as SubjectPublicKeyInfo, both base64.</returns>
    public static (string PrivateKey, string PublicKey) CreateKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (Convert.ToBase64String(key.ExportPkcs8PrivateKey()), Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    }

    /// <summary>Signs a release.</summary>
    /// <param name="release">The release to publish.</param>
    /// <param name="privateKey">The PKCS#8 private key in base64 (<see cref="CreateKey"/>).</param>
    /// <returns>The manifest file's text.</returns>
    /// <exception cref="UpdateException"><see cref="UpdateError.BadSignature"/> when the key cannot be read.</exception>
    public static string Sign(UpdateRelease release, string privateKey)
    {
        ArgumentNullException.ThrowIfNull(release);
        var payload = WritePayload(release);
        byte[] signature;
        try
        {
            using var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(Convert.FromBase64String(privateKey.Trim()), out _);
            if (key.KeySize != 256)
            {
                throw new UpdateException(UpdateError.BadSignature, "The update key is not a P-256 key. Make one with 'oneapp update-key'.");
            }

            signature = key.SignData(payload, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            throw new UpdateException(UpdateError.BadSignature, "The update key cannot be read. Make one with 'oneapp update-key'.", e);
        }

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("schema", 1);
            w.WriteString("payload", Convert.ToBase64String(payload));
            w.WriteString("signature", Convert.ToBase64String(signature));
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray()) + "\n";
    }

    /// <summary>Checks a manifest's signature and reads the release.</summary>
    /// <param name="manifest">The manifest file's bytes.</param>
    /// <param name="publicKey">The SubjectPublicKeyInfo in base64 the app trusts.</param>
    /// <returns>The release.</returns>
    /// <exception cref="UpdateException"><see cref="UpdateError.BadManifest"/>, <see cref="UpdateError.BadSignature"/> or <see cref="UpdateError.NoPublicKey"/>.</exception>
    public static UpdateRelease Verify(ReadOnlySpan<byte> manifest, string? publicKey)
    {
        if (string.IsNullOrWhiteSpace(publicKey))
        {
            throw new UpdateException(UpdateError.NoPublicKey, "This app was built without an update key (set <OneAppUpdateKey> in the project, from 'oneapp update-key'), so it cannot trust an update.");
        }

        if (manifest.Length is 0 or > MaxManifestBytes)
        {
            throw new UpdateException(UpdateError.BadManifest, "The update manifest is empty or larger than 1 MiB.");
        }

        byte[] payload;
        byte[] signature;
        try
        {
            using var doc = JsonDocument.Parse(manifest.ToArray());
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number || schema.GetInt32() != 1
                || !root.TryGetProperty("payload", out var p) || p.ValueKind != JsonValueKind.String || !root.TryGetProperty("signature", out var s) || s.ValueKind != JsonValueKind.String)
            {
                throw new UpdateException(UpdateError.BadManifest, "The update manifest is not a signed envelope with schema 1.");
            }

            payload = Convert.FromBase64String(p.GetString()!);
            signature = Convert.FromBase64String(s.GetString()!);
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException)
        {
            throw new UpdateException(UpdateError.BadManifest, "The update manifest cannot be read: " + e.Message, e);
        }

        bool valid;
        try
        {
            valid = signature.Length == 64 && VerifyEcdsa(Convert.FromBase64String(publicKey.Trim()), payload, signature);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            throw new UpdateException(UpdateError.BadSignature, "The app's update key cannot be read, or the signature is malformed.", e);
        }

        if (!valid)
        {
            throw new UpdateException(UpdateError.BadSignature, "The update manifest's signature does not match the app's update key. It was changed after signing, or signed with another key.");
        }

        return ReadPayload(payload);
    }

    /// <summary>Checks an ECDSA P-256 / SHA-256 signature in IEEE P1363 form. The app supplies it through the platform layer; the command-line tool, which shares this file, uses the runtime's.</summary>
    private static partial bool VerifyEcdsa(byte[] publicKeySpki, byte[] data, byte[] signature);

    /// <summary>Reads the release out of a payload without checking a signature; for tools that merge manifests they wrote.</summary>
    /// <param name="manifest">The manifest file's text.</param>
    /// <returns>The release.</returns>
    /// <exception cref="UpdateException"><see cref="UpdateError.BadManifest"/>.</exception>
    public static UpdateRelease ReadUnverified(string manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        try
        {
            using var doc = JsonDocument.Parse(manifest);
            return ReadPayload(Convert.FromBase64String(doc.RootElement.GetProperty("payload").GetString()!));
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            throw new UpdateException(UpdateError.BadManifest, "The update manifest cannot be read: " + e.Message, e);
        }
    }

    private static byte[] WritePayload(UpdateRelease r)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("app", r.App);
            w.WriteString("version", r.Version);
            w.WriteString("minimumVersion", r.MinimumVersion);
            w.WriteString("published", r.Published?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            w.WriteString("notes", r.Notes);
            w.WriteStartArray("files");
            foreach (var f in r.Files)
            {
                w.WriteStartObject();
                w.WriteString("target", f.Target);
                w.WriteString("arch", f.Arch);
                w.WriteString("url", f.Url);
                w.WriteNumber("size", f.Size);
                w.WriteString("sha256", f.Sha256);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return ms.ToArray();
    }

    private static UpdateRelease ReadPayload(byte[] payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            var app = Str(root, "app") ?? throw new FormatException("'app' is missing");
            var version = Str(root, "version") ?? throw new FormatException("'version' is missing");
            if (!UpdateVersion.TryParse(version, out _))
            {
                throw new FormatException($"'{version}' is not a version");
            }

            var min = Str(root, "minimumVersion");
            if (min is not null && !UpdateVersion.TryParse(min, out _))
            {
                throw new FormatException($"'{min}' is not a version");
            }

            DateTimeOffset? published = Str(root, "published") is { } ps ? DateTimeOffset.Parse(ps, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) : null;
            var files = new List<UpdateFile>();
            if (root.TryGetProperty("files", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                if (arr.GetArrayLength() > MaxFiles)
                {
                    throw new FormatException("too many files");
                }

                foreach (var f in arr.EnumerateArray())
                {
                    var size = f.GetProperty("size").GetInt64();
                    var hash = Str(f, "sha256") ?? throw new FormatException("'sha256' is missing");
                    if (size < 0 || hash.Length != 64 || !hash.All(char.IsAsciiHexDigit))
                    {
                        throw new FormatException("a file has a bad size or hash");
                    }

                    files.Add(new UpdateFile(Str(f, "target") ?? throw new FormatException("'target' is missing"), Str(f, "arch") ?? throw new FormatException("'arch' is missing"),
                        Str(f, "url") ?? throw new FormatException("'url' is missing"), size, hash.ToLowerInvariant()));
                }
            }

            return new UpdateRelease(app, version, min, published, Str(root, "notes"), files);
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or OverflowException)
        {
            throw new UpdateException(UpdateError.BadManifest, "The update manifest's contents are malformed: " + e.Message, e);
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}

/// <summary>Dotted-number versions with an optional pre-release suffix (<c>1.2.3</c>, <c>2.0.0-beta.1</c>), ordered as semantic versions are.</summary>
public static class UpdateVersion
{
    /// <summary>Reads a version.</summary>
    /// <param name="text">The text.</param>
    /// <param name="numbers">Its numeric parts (at least one).</param>
    /// <returns>True when it is one.</returns>
    public static bool TryParse(string? text, out int[] numbers) => TryParse(text, out numbers, out _);

    private static bool TryParse(string? text, out int[] numbers, out string pre)
    {
        numbers = [];
        pre = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var core = text.Trim();
        var plus = core.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            core = core[..plus];
        }

        var dash = core.IndexOf('-', StringComparison.Ordinal);
        if (dash >= 0)
        {
            pre = core[(dash + 1)..];
            core = core[..dash];
        }

        var parts = core.Split('.');
        if (parts.Length > 4)
        {
            return false;
        }

        var list = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out list[i]))
            {
                return false;
            }
        }

        numbers = list;
        return true;
    }

    /// <summary>Orders two versions; a pre-release sorts before the release it leads to.</summary>
    /// <param name="a">The first version.</param>
    /// <param name="b">The second version.</param>
    /// <returns>Negative when <paramref name="a"/> is older, zero when equal, positive when newer.</returns>
    /// <exception cref="FormatException">Either is not a version.</exception>
    public static int Compare(string a, string b)
    {
        if (!TryParse(a, out var x, out var xp) || !TryParse(b, out var y, out var yp))
        {
            throw new FormatException($"'{a}' or '{b}' is not a version.");
        }

        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var c = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
            if (c != 0)
            {
                return c;
            }
        }

        if (xp.Length == 0 || yp.Length == 0)
        {
            return xp.Length == yp.Length ? 0 : xp.Length == 0 ? 1 : -1;
        }

        var xs = xp.Split('.');
        var ys = yp.Split('.');
        for (var i = 0; i < Math.Min(xs.Length, ys.Length); i++)
        {
            var xn = int.TryParse(xs[i], NumberStyles.None, CultureInfo.InvariantCulture, out var xv);
            var yn = int.TryParse(ys[i], NumberStyles.None, CultureInfo.InvariantCulture, out var yv);
            var c = xn && yn ? xv.CompareTo(yv) : xn ? -1 : yn ? 1 : string.CompareOrdinal(xs[i], ys[i]);
            if (c != 0)
            {
                return c;
            }
        }

        return xs.Length.CompareTo(ys.Length);
    }
}
