using System.Security;
using System.Text;

namespace OneApp.Cli;

/// <summary>
/// What a project declares about how the system reaches the app, and the text each system wants for it: URL schemes (the
/// <c>OneAppUrlScheme</c> items, or the <c>OneAppUrlSchemes</c> property) and permission usage strings (the <c>OneAppPermissionUsage</c> items,
/// whose <c>Description</c> metadata is the sentence the system shows when it asks).
/// </summary>
/// <remarks>
/// <code>
/// &lt;ItemGroup&gt;
///   &lt;OneAppUrlScheme Include="myapp" /&gt;
///   &lt;OneAppPermissionUsage Include="Camera" Description="Scans the code on your badge." /&gt;
/// &lt;/ItemGroup&gt;
/// </code>
/// </remarks>
internal static class Declarations
{
    /// <summary>The project properties the declarations come from; <see cref="Installer.ReadProperties"/> also reads the two item types.</summary>
    internal const string SchemesProperty = "OneAppUrlSchemes";

    /// <summary>The project property that turns push notifications on (<c>OneAppPush</c> = true).</summary>
    internal const string PushProperty = "OneAppPush";

    /// <summary>True when the project asks for push: iOS gets the <c>aps-environment</c> entitlement and the <c>remote-notification</c> background mode, Android the receiver and its permissions.</summary>
    internal static bool Push(IReadOnlyDictionary<string, string> p) => string.Equals(p.GetValueOrDefault(PushProperty)?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The key <see cref="Installer.ReadProperties"/> sets to <c>true</c> when the project references <c>RecursiveAI.OnePlatform.Firebase</c> (its libraries are declared as
    /// <c>OnePlatformFirebaseLibrary</c> items): the Android package then carries Firebase Messaging, and push needs no other setup.
    /// </summary>
    internal const string FirebaseKey = "OnePlatformFirebase";

    /// <summary>True when the project references the Firebase adapter.</summary>
    internal static bool Firebase(IReadOnlyDictionary<string, string> p) => p.GetValueOrDefault(FirebaseKey) == "true";

    /// <summary>The key under which <see cref="Installer.ReadProperties"/> returns the usage items, one <c>Kind=Description</c> per line.</summary>
    internal const string UsageKey = "OneAppPermissionUsage";

    // Schemes that already mean something to every browser and mail client: an app never takes them over.
    private static readonly string[] Refused = ["http", "https", "file", "ftp", "mailto", "javascript", "data", "about", "blob", "ws", "wss"];

    internal static readonly string[] PermissionKinds = ["Camera", "Microphone", "Notifications", "Location", "Biometrics"];

    /// <summary>The valid, lower-case, distinct schemes the project declares.</summary>
    /// <exception cref="CliException">A scheme is not valid (RFC 3986: a letter, then letters, digits, <c>+</c>, <c>-</c> or <c>.</c>) or is a web, file or mail scheme.</exception>
    internal static IReadOnlyList<string> Schemes(IReadOnlyDictionary<string, string> p)
    {
        var list = new List<string>();
        foreach (var raw in (p.GetValueOrDefault(SchemesProperty) ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var scheme = raw.TrimEnd(':').ToLowerInvariant();
            if (scheme.Length is 0 or > 64 || !char.IsAsciiLetter(scheme[0]) || !scheme.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
            {
                throw new CliException("bad_url_scheme", $"'{raw}' is not a URL scheme: letters, digits, '+', '-' and '.', starting with a letter (OneAppUrlScheme).", 2);
            }

            if (Array.IndexOf(Refused, scheme) >= 0)
            {
                throw new CliException("bad_url_scheme", $"'{raw}' is a scheme the system's browsers and mail clients own; an app declares its own (OneAppUrlScheme).", 2);
            }

            if (!list.Contains(scheme))
            {
                list.Add(scheme);
            }
        }

        return list;
    }

    /// <summary>The usage descriptions by permission, from the <c>OneAppPermissionUsage</c> items.</summary>
    /// <exception cref="CliException">An item names something other than Camera, Microphone, Notifications, Location or Biometrics.</exception>
    internal static IReadOnlyDictionary<string, string> Usage(IReadOnlyDictionary<string, string> p)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in (p.GetValueOrDefault(UsageKey) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var at = line.IndexOf('=', StringComparison.Ordinal);
            var kind = (at < 0 ? line : line[..at]).Trim();
            var match = Array.Find(PermissionKinds, k => string.Equals(k, kind, StringComparison.OrdinalIgnoreCase))
                ?? throw new CliException("bad_permission", $"'{kind}' is not a permission (OneAppPermissionUsage): use {string.Join(", ", PermissionKinds)}.", 2);
            map[match] = at < 0 ? "" : line[(at + 1)..].Trim();
        }

        return map;
    }

    /// <summary>The Android permissions the usage items imply, so one declaration covers every platform.</summary>
    internal static IEnumerable<string> AndroidPermissions(IReadOnlyDictionary<string, string> usage) => usage.Keys.SelectMany(k => k switch
    {
        "Camera" => ["android.permission.CAMERA"],
        "Microphone" => ["android.permission.RECORD_AUDIO"],
        "Notifications" => ["android.permission.POST_NOTIFICATIONS"],
        // Android 12 and later let the person give an approximate position, so the app declares both.
        "Biometrics" => ["android.permission.USE_BIOMETRIC"],
        _ => (string[])["android.permission.ACCESS_FINE_LOCATION", "android.permission.ACCESS_COARSE_LOCATION"],
    });

    /// <summary>The Info.plist keys a permission needs on macOS and iOS (notifications need none: the app asks at run time).</summary>
    internal static IEnumerable<(string Key, string Text)> PlistUsage(IReadOnlyDictionary<string, string> usage)
    {
        foreach (var (kind, text) in usage)
        {
            var key = kind switch
            {
                "Camera" => "NSCameraUsageDescription",
                "Microphone" => "NSMicrophoneUsageDescription",
                "Location" => "NSLocationWhenInUseUsageDescription",
                "Biometrics" => "NSFaceIDUsageDescription",
                _ => null,
            };
            if (key is not null)
            {
                yield return (key, text.Length > 0 ? text : $"This app uses the {kind.ToLowerInvariant()}.");
            }
        }
    }

    /// <summary>The <c>CFBundleURLTypes</c> entry (Info.plist), at the nesting a macOS or iOS dictionary has; empty with no schemes.</summary>
    internal static string PlistUrlTypes(string bundleId, IReadOnlyList<string> schemes, string indent)
    {
        if (schemes.Count == 0)
        {
            return "";
        }

        static string X(string s) => SecurityElement.Escape(s) ?? "";
        var sb = new StringBuilder();
        sb.Append(indent).Append("<key>CFBundleURLTypes</key>\n").Append(indent).Append("<array>\n");
        sb.Append(indent).Append("  <dict>\n");
        sb.Append(indent).Append("    <key>CFBundleURLName</key>\n").Append(indent).Append("    <string>").Append(X(bundleId)).Append("</string>\n");
        sb.Append(indent).Append("    <key>CFBundleTypeRole</key>\n").Append(indent).Append("    <string>Viewer</string>\n");
        sb.Append(indent).Append("    <key>CFBundleURLSchemes</key>\n").Append(indent).Append("    <array>\n");
        foreach (var s in schemes)
        {
            sb.Append(indent).Append("      <string>").Append(X(s)).Append("</string>\n");
        }

        sb.Append(indent).Append("    </array>\n").Append(indent).Append("  </dict>\n").Append(indent).Append("</array>\n");
        return sb.ToString();
    }

    /// <summary>The usage-description entries of an Info.plist, one key and string each.</summary>
    internal static string PlistUsageEntries(IReadOnlyDictionary<string, string> usage, string indent)
    {
        var sb = new StringBuilder();
        foreach (var (key, text) in PlistUsage(usage))
        {
            sb.Append(indent).Append("<key>").Append(key).Append("</key>\n").Append(indent).Append("<string>").Append(SecurityElement.Escape(text)).Append("</string>\n");
        }

        return sb.ToString();
    }

    /// <summary>The <c>intent-filter</c> elements for the app's activity: a link with the scheme opens the app (an <c>android.intent.action.VIEW</c> intent).</summary>
    internal static string AndroidIntentFilters(IReadOnlyList<string> schemes)
    {
        var sb = new StringBuilder();
        foreach (var s in schemes)
        {
            sb.Append("      <intent-filter><action android:name='android.intent.action.VIEW'/><category android:name='android.intent.category.DEFAULT'/><category android:name='android.intent.category.BROWSABLE'/><data android:scheme='")
              .Append(SecurityElement.Escape(s)).Append("'/></intent-filter>\n");
        }

        return sb.ToString();
    }

    /// <summary>The <c>MimeType</c> line of a desktop entry (Desktop Entry and Shared MIME-info specifications: a scheme handler is <c>x-scheme-handler/NAME</c>); empty with no schemes.</summary>
    internal static string DesktopMimeType(IReadOnlyList<string> schemes) =>
        schemes.Count == 0 ? "" : "MimeType=" + string.Concat(schemes.Select(s => "x-scheme-handler/" + s + ";")) + "\n";

    /// <summary>The scheme names a desktop entry's <c>MimeType</c> line declares.</summary>
    internal static IReadOnlyList<string> SchemesOfDesktopEntry(string text)
    {
        const string Prefix = "x-scheme-handler/";
        var found = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            if (!line.StartsWith("MimeType=", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var type in line["MimeType=".Length..].Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                if (type.StartsWith(Prefix, StringComparison.Ordinal) && type.Length > Prefix.Length)
                {
                    found.Add(type[Prefix.Length..]);
                }
            }
        }

        return found;
    }

    /// <summary>The user's mimeapps.list (Associations of MIME types: <c>$XDG_CONFIG_HOME/mimeapps.list</c>).</summary>
    internal static string MimeAppsPath() =>
        Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c && Path.IsPathRooted(c) ? c : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "mimeapps.list");

    /// <summary>Makes the desktop entry the user's default handler of each scheme, replacing an earlier default of this app only in the sense that the line is rewritten.</summary>
    internal static void SetLinuxDefaults(string path, string desktopId, IReadOnlyList<string> schemes)
    {
        if (schemes.Count == 0)
        {
            return;
        }

        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
        foreach (var s in schemes)
        {
            lines = SetDefault(lines, "x-scheme-handler/" + s, desktopId);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Join('\n', lines) + "\n", new UTF8Encoding(false));
    }

    /// <summary>Takes this entry out of the user's defaults again. Other applications' defaults stay.</summary>
    internal static bool RemoveLinuxDefaults(string path, string desktopId)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        var lines = File.ReadAllLines(path).ToList();
        var section = "";
        var changed = false;
        var result = new List<string>();
        foreach (var line in lines)
        {
            if (line.StartsWith('['))
            {
                section = line.Trim();
                result.Add(line);
                continue;
            }

            var at = line.IndexOf('=', StringComparison.Ordinal);
            if (at > 0 && line.StartsWith("x-scheme-handler/", StringComparison.Ordinal) && section is "[Default Applications]" or "[Added Associations]")
            {
                var apps = line[(at + 1)..].Split(';', StringSplitOptions.RemoveEmptyEntries).Where(a => a != desktopId).ToArray();
                if (apps.Length != line[(at + 1)..].Split(';', StringSplitOptions.RemoveEmptyEntries).Length)
                {
                    changed = true;
                    if (apps.Length > 0)
                    {
                        result.Add(line[..(at + 1)] + string.Join(';', apps) + ";");
                    }

                    continue;
                }
            }

            result.Add(line);
        }

        if (changed)
        {
            File.WriteAllText(path, string.Join('\n', result) + "\n", new UTF8Encoding(false));
        }

        return changed;
    }

    private static List<string> SetDefault(List<string> lines, string mime, string desktopId)
    {
        var start = lines.FindIndex(l => l.Trim() == "[Default Applications]");
        if (start < 0)
        {
            if (lines.Count > 0 && lines[^1].Length > 0)
            {
                lines.Add("");
            }

            lines.Add("[Default Applications]");
            lines.Add(mime + "=" + desktopId + ";");
            return lines;
        }

        var end = lines.FindIndex(start + 1, l => l.StartsWith('['));
        if (end < 0)
        {
            end = lines.Count;
        }

        for (var i = start + 1; i < end; i++)
        {
            if (lines[i].StartsWith(mime + "=", StringComparison.Ordinal))
            {
                lines[i] = mime + "=" + desktopId + ";";
                return lines;
            }
        }

        lines.Insert(end, mime + "=" + desktopId + ";");
        return lines;
    }
}
