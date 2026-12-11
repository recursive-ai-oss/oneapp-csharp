using System.Globalization;
using System.Xml.Linq;

namespace OneApp.Cli.Ios;

/// <summary>What a development or distribution provisioning profile says, as far as signing an app with it needs.</summary>
/// <param name="File">The profile's path.</param>
/// <param name="Name">Its name.</param>
/// <param name="Team">The team identifier (the application identifier prefix).</param>
/// <param name="AppIdPattern">The application identifier the profile allows, without the team: a bundle id or a wildcard such as <c>com.example.*</c>.</param>
/// <param name="Expires">When it stops being accepted.</param>
/// <param name="Devices">UDIDs it lists, lower case; empty for a distribution profile.</param>
/// <param name="AllDevices">True for an enterprise profile that is not limited to listed devices.</param>
/// <param name="GetTaskAllow">True for a development profile (a debugger may attach).</param>
/// <param name="CertificateSha1">SHA-1 thumbprint of every certificate the profile lists, upper-case hex; the identity to sign with is one of them.</param>
/// <param name="ApsEnvironment">The push environment the profile allows (<c>development</c> or <c>production</c>), or null when the profile has no Push Notifications capability.</param>
internal sealed record IosProfile(string File, string Name, string Team, string AppIdPattern, DateTimeOffset Expires, IReadOnlySet<string> Devices, bool AllDevices, bool GetTaskAllow, IReadOnlySet<string> CertificateSha1, string? ApsEnvironment = null)
{
    private static readonly string[] SearchFolders =
    [
        "Library/MobileDevice/Provisioning Profiles",
        "Library/Developer/Xcode/UserData/Provisioning Profiles",
    ];

    /// <summary>True when the profile accepts an app with this bundle identifier.</summary>
    public bool Covers(string bundleId) =>
        AppIdPattern.EndsWith(".*", StringComparison.Ordinal)
            ? bundleId.StartsWith(AppIdPattern.AsSpan(0, AppIdPattern.Length - 1), StringComparison.Ordinal)
            : AppIdPattern == "*" || AppIdPattern == bundleId;

    /// <summary>The entitlements to sign with: the profile's application identifier made explicit for the bundle, its team and its debugger flag.</summary>
    /// <param name="bundleId">The app's bundle identifier.</param>
    /// <param name="push">True adds <c>aps-environment</c>, the capability the system checks before it hands the app a push token.</param>
    public string Entitlements(string bundleId, bool push = false) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
        + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
        + "<plist version=\"1.0\">\n<dict>\n"
        + $"  <key>application-identifier</key><string>{System.Security.SecurityElement.Escape(Team + "." + bundleId)}</string>\n"
        + $"  <key>com.apple.developer.team-identifier</key><string>{System.Security.SecurityElement.Escape(Team)}</string>\n"
        + $"  <key>get-task-allow</key><{(GetTaskAllow ? "true" : "false")}/>\n"
        + (push ? $"  <key>aps-environment</key><string>{System.Security.SecurityElement.Escape(ApsEnvironment ?? (GetTaskAllow ? "development" : "production"))}</string>\n" : "")
        + "</dict>\n</plist>\n";

    /// <summary>Reads a profile with <c>security cms -D</c> (the file is a signed envelope around a property list).</summary>
    public static async Task<IosProfile?> ReadAsync(string file)
    {
        var (code, output, _) = await Tools.RunAsync("security", ["cms", "-D", "-i", file]).ConfigureAwait(false);
        if (code != 0)
        {
            return null;
        }

        try
        {
            return Parse(file, output);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Parses the decoded property list text of a profile.</summary>
    internal static IosProfile Parse(string file, string plistXml)
    {
        var root = XDocument.Parse(plistXml, LoadOptions.None).Root?.Element("dict") ?? throw new InvalidOperationException("not a property list");
        var d = Dict(root);
        string Str(string key) => d.TryGetValue(key, out var v) && v.Name == "string" ? v.Value : "";
        var team = d.TryGetValue("TeamIdentifier", out var t) && t.Elements("string").FirstOrDefault() is { } ts ? ts.Value : throw new InvalidOperationException("no team");
        var ents = d.TryGetValue("Entitlements", out var e) ? Dict(e) : [];
        var appId = ents.TryGetValue("application-identifier", out var a) ? a.Value : throw new InvalidOperationException("no application identifier");
        var pattern = appId.StartsWith(team + ".", StringComparison.Ordinal) ? appId[(team.Length + 1)..] : appId;
        var expires = d.TryGetValue("ExpirationDate", out var x) ? DateTimeOffset.Parse(x.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) : DateTimeOffset.MinValue;
        var devices = d.TryGetValue("ProvisionedDevices", out var pd)
            ? pd.Elements("string").Select(s => s.Value.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal)
            : [];
        var certs = d.TryGetValue("DeveloperCertificates", out var dc)
            ? dc.Elements("data").Select(c => System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(Convert.FromBase64String(string.Concat(c.Value.Where(ch => !char.IsWhiteSpace(ch))))).Thumbprint).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : [];
        return new IosProfile(
            file, Str("Name"), team, pattern, expires, devices,
            d.TryGetValue("ProvisionsAllDevices", out var all) && all.Name == "true",
            ents.TryGetValue("get-task-allow", out var gta) && gta.Name == "true",
            certs,
            ents.TryGetValue("aps-environment", out var aps) && aps.Name == "string" ? aps.Value : null);
    }

    private static Dictionary<string, XElement> Dict(XElement dict)
    {
        var result = new Dictionary<string, XElement>(StringComparer.Ordinal);
        var nodes = dict.Elements().ToList();
        for (var i = 0; i + 1 < nodes.Count; i++)
        {
            if (nodes[i].Name == "key")
            {
                result[nodes[i].Value] = nodes[i + 1];
                i++;
            }
        }

        return result;
    }

    /// <summary>
    /// Finds the profile to sign a device build with: <paramref name="explicitFile"/> when given, else the newest unexpired profile in the folders
    /// Xcode keeps (and <paramref name="extraFolder"/>) that covers the bundle id, lists the device when one is named, and is a development profile
    /// when <paramref name="development"/> is true.
    /// </summary>
    public static async Task<IosProfile> FindAsync(string bundleId, string? explicitFile, string? extraFolder, string? deviceUdid, bool development)
    {
        if (explicitFile is not null)
        {
            if (!System.IO.File.Exists(explicitFile))
            {
                throw new CliException("ios_profile_missing", $"The provisioning profile '{explicitFile}' does not exist.", 2);
            }

            var p = await ReadAsync(explicitFile).ConfigureAwait(false) ?? throw new CliException("ios_profile_unreadable", $"'{explicitFile}' is not a provisioning profile (security cms could not decode it).", 2);
            Check(p, bundleId, deviceUdid, development);
            return p;
        }

        var folders = SearchFolders.Select(f => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), f)).ToList();
        if (extraFolder is not null)
        {
            folders.Insert(0, extraFolder);
        }

        var seen = new List<string>();
        var matches = new List<IosProfile>();
        foreach (var file in folders.Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f, "*.mobileprovision")))
        {
            if (await ReadAsync(file).ConfigureAwait(false) is not { } p)
            {
                continue;
            }

            seen.Add($"{p.Name} ({p.AppIdPattern})");
            try
            {
                Check(p, bundleId, deviceUdid, development);
                matches.Add(p);
            }
            catch (CliException)
            {
                // Not this app's profile.
            }
        }

        if (matches.Count == 0)
        {
            throw new CliException(
                "ios_profile_none",
                $"No {(development ? "development" : "distribution")} provisioning profile covers '{bundleId}'" + (deviceUdid is null ? "" : $" and the device {deviceUdid}") + ". "
                + (seen.Count == 0 ? "None are installed." : "Found: " + string.Join("; ", seen) + ".")
                + " Make one for the bundle id (an App ID with the device registered, in your developer account) and pass it with --ios-profile FILE, or put it in ~/Library/MobileDevice/Provisioning Profiles.",
                2);
        }

        return matches.OrderByDescending(m => m.Expires).First();
    }

    private static void Check(IosProfile p, string bundleId, string? udid, bool development)
    {
        if (p.Expires <= DateTimeOffset.UtcNow)
        {
            throw new CliException("ios_profile_expired", $"The provisioning profile '{p.Name}' expired on {p.Expires:yyyy-MM-dd}.", 2);
        }

        if (!p.Covers(bundleId))
        {
            throw new CliException("ios_profile_app_id", $"The provisioning profile '{p.Name}' is for '{p.AppIdPattern}', not '{bundleId}'.", 2);
        }

        if (development && !p.GetTaskAllow)
        {
            throw new CliException("ios_profile_kind", $"The provisioning profile '{p.Name}' is not a development profile (get-task-allow is off).", 2);
        }

        if (!development && p.GetTaskAllow)
        {
            throw new CliException("ios_profile_kind", $"The provisioning profile '{p.Name}' is a development profile; a distribution build needs a distribution one.", 2);
        }

        if (udid is not null && !p.AllDevices && p.Devices.Count > 0 && !p.Devices.Contains(udid.ToLowerInvariant()))
        {
            throw new CliException("ios_profile_device", $"The provisioning profile '{p.Name}' does not list the device {udid}; register it in your developer account and make a new profile.", 2);
        }
    }
}
