using System.Security;
using System.Text;

namespace OneApp.Cli;

/// <summary>
/// What a project declares about how the system reaches the app, and the text each system wants for it: URL schemes (the
/// <c>OneAppUrlScheme</c> items, or the <c>OneAppUrlSchemes</c> property), file types (the <c>OneAppDocumentType</c> items) and permission usage strings (the <c>OneAppPermissionUsage</c> items,
/// whose <c>Description</c> metadata is the sentence the system shows when it asks).
/// </summary>
/// <remarks>
/// <code>
/// &lt;ItemGroup&gt;
///   &lt;OneAppUrlScheme Include="myapp" /&gt;
///   &lt;OneAppDocumentType Include=".note" MimeType="application/x-myapp-note" Description="Note" Role="Editor" /&gt;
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

    /// <summary>The key under which <see cref="Installer.ReadProperties"/> returns the <c>OneAppDocumentType</c> items, one per line, fields separated by a tab.</summary>
    internal const string DocumentTypesKey = "OneAppDocumentTypes";

    /// <summary>
    /// One file type a project declares. <see cref="Defines"/> says the app introduces the media type (a Linux shared-mime-info entry, a macOS exported type)
    /// rather than naming one the system already knows.
    /// </summary>
    internal sealed record DocType(string Extension, string MimeType, string Description, bool Editor, bool Defines, string Uti);

    // Apple's identifiers for media types apps commonly open without defining them.
    private static readonly Dictionary<string, string> KnownUtis = new(StringComparer.Ordinal)
    {
        ["text/plain"] = "public.plain-text", ["text/csv"] = "public.comma-separated-values-text", ["text/html"] = "public.html", ["text/markdown"] = "net.daringfireball.markdown",
        ["application/json"] = "public.json", ["application/xml"] = "public.xml", ["application/pdf"] = "com.adobe.pdf", ["image/png"] = "public.png", ["image/jpeg"] = "public.jpeg",
    };

    /// <summary>The document types the project declares, in order, each extension once.</summary>
    /// <exception cref="CliException">An extension or media type is malformed, the role is neither Editor nor Viewer, or an extension is declared twice.</exception>
    internal static IReadOnlyList<DocType> DocumentTypes(IReadOnlyDictionary<string, string> p)
    {
        var bundleId = p.GetValueOrDefault("OneAppId") is { Length: > 0 } id ? id : "app";
        var list = new List<DocType>();
        foreach (var line in (p.GetValueOrDefault(DocumentTypesKey) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = line.Split('\t');
            var ext = f[0].Trim().TrimStart('.').ToLowerInvariant();
            if (ext.Length is 0 or > 16 || !ext.All(char.IsAsciiLetterOrDigit))
            {
                throw new CliException("bad_document_type", $"'{f[0]}' is not a file extension: a dot and up to 16 letters or digits, such as .md (OneAppDocumentType).", 2);
            }

            var mime = (f.Length > 1 ? f[1] : "").Trim().ToLowerInvariant();
            var slash = mime.IndexOf('/', StringComparison.Ordinal);
            if (slash <= 0 || slash == mime.Length - 1 || mime.Length > 127 || mime.Count(c => c == '/') != 1
                || !mime.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '.' or '+' or '_'))
            {
                throw new CliException("bad_document_type", $"The OneAppDocumentType for '.{ext}' needs a MimeType such as application/x-myapp-note (type/subtype, lower case).", 2);
            }

            var role = (f.Length > 3 ? f[3] : "").Trim();
            if (role.Length > 0 && !role.Equals("Editor", StringComparison.OrdinalIgnoreCase) && !role.Equals("Viewer", StringComparison.OrdinalIgnoreCase))
            {
                throw new CliException("bad_document_type", $"The role '{role}' of '.{ext}' is not Editor or Viewer (OneAppDocumentType).", 2);
            }

            if (list.Exists(d => d.Extension == ext))
            {
                throw new CliException("bad_document_type", $"The file extension '.{ext}' is declared twice (OneAppDocumentType).", 2);
            }

            var description = f.Length > 2 && f[2].Trim().Length > 0 ? f[2].Trim() : "." + ext + " file";
            // A media type the app makes up (application/x-…, vnd.…) is the app's to define; one like text/plain already exists.
            var defines = f.Length > 4 && f[4].Trim().Length > 0
                ? string.Equals(f[4].Trim(), "true", StringComparison.OrdinalIgnoreCase)
                : mime.StartsWith("application/x-", StringComparison.Ordinal) || mime.StartsWith("application/vnd.", StringComparison.Ordinal);
            var uti = f.Length > 5 && f[5].Trim().Length > 0 ? f[5].Trim() : defines ? bundleId + "." + ext : KnownUtis.GetValueOrDefault(mime)
                ?? throw new CliException("bad_document_type", $"'.{ext}' ({mime}) is a type the system already defines, so the Apple type identifier is needed: set Uti on the OneAppDocumentType, such as public.plain-text.", 2);
            list.Add(new DocType(ext, mime, description, !role.Equals("Viewer", StringComparison.OrdinalIgnoreCase), defines, uti));
        }

        return list;
    }

    /// <summary>The distinct media types of the declared documents, in order.</summary>
    internal static IReadOnlyList<string> MimeTypes(IReadOnlyList<DocType> types) => [.. types.Select(t => t.MimeType).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The shared-mime-info package file that defines the app's own media types (Shared MIME-info Database specification), or null when it defines none.
    /// A glob per extension; the comment is the description of the first extension of the type.
    /// </summary>
    internal static string? SharedMimeInfo(IReadOnlyList<DocType> types)
    {
        var own = types.Where(t => t.Defines).GroupBy(t => t.MimeType).ToList();
        if (own.Count == 0)
        {
            return null;
        }

        static string X(string s) => SecurityElement.Escape(s) ?? "";
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<mime-info xmlns=\"http://www.freedesktop.org/standards/shared-mime-info\">\n");
        foreach (var g in own)
        {
            sb.Append("  <mime-type type=\"").Append(X(g.Key)).Append("\">\n");
            sb.Append("    <comment>").Append(X(g.First().Description)).Append("</comment>\n");
            foreach (var t in g)
            {
                sb.Append("    <glob pattern=\"*.").Append(X(t.Extension)).Append("\"/>\n");
            }

            sb.Append("  </mime-type>\n");
        }

        sb.Append("</mime-info>\n");
        return sb.ToString();
    }

    /// <summary>The <c>CFBundleDocumentTypes</c> and <c>UTExportedTypeDeclarations</c> entries (Info.plist), at the nesting a macOS or iOS dictionary has; empty with no types.</summary>
    /// <param name="types">The declared types.</param>
    /// <param name="indent">The indentation of the dictionary's entries.</param>
    /// <param name="inPlace">Adds <c>LSSupportsOpeningDocumentsInPlace</c>, which iOS asks for (macOS opens files where they already are).</param>
    internal static string PlistDocumentTypes(IReadOnlyList<DocType> types, string indent, bool inPlace)
    {
        if (types.Count == 0)
        {
            return "";
        }

        static string X(string s) => SecurityElement.Escape(s) ?? "";
        var sb = new StringBuilder();
        sb.Append(indent).Append("<key>CFBundleDocumentTypes</key>\n").Append(indent).Append("<array>\n");
        foreach (var t in types)
        {
            sb.Append(indent).Append("  <dict>\n");
            sb.Append(indent).Append("    <key>CFBundleTypeName</key><string>").Append(X(t.Description)).Append("</string>\n");
            sb.Append(indent).Append("    <key>CFBundleTypeRole</key><string>").Append(t.Editor ? "Editor" : "Viewer").Append("</string>\n");
            sb.Append(indent).Append("    <key>LSHandlerRank</key><string>").Append(t.Defines ? "Owner" : "Alternate").Append("</string>\n");
            sb.Append(indent).Append("    <key>LSItemContentTypes</key><array><string>").Append(X(t.Uti)).Append("</string></array>\n");
            sb.Append(indent).Append("  </dict>\n");
        }

        sb.Append(indent).Append("</array>\n");
        var exported = types.Where(t => t.Defines).ToList();
        if (exported.Count > 0)
        {
            // An exported declaration says what the app's own types are: a name, what they are made of, and the extension and media type that identify them.
            sb.Append(indent).Append("<key>UTExportedTypeDeclarations</key>\n").Append(indent).Append("<array>\n");
            foreach (var t in exported)
            {
                sb.Append(indent).Append("  <dict>\n");
                sb.Append(indent).Append("    <key>UTTypeIdentifier</key><string>").Append(X(t.Uti)).Append("</string>\n");
                sb.Append(indent).Append("    <key>UTTypeDescription</key><string>").Append(X(t.Description)).Append("</string>\n");
                sb.Append(indent).Append("    <key>UTTypeConformsTo</key><array><string>public.data</string></array>\n");
                sb.Append(indent).Append("    <key>UTTypeTagSpecification</key>\n").Append(indent).Append("    <dict>\n");
                sb.Append(indent).Append("      <key>public.filename-extension</key><array><string>").Append(X(t.Extension)).Append("</string></array>\n");
                sb.Append(indent).Append("      <key>public.mime-type</key><array><string>").Append(X(t.MimeType)).Append("</string></array>\n");
                sb.Append(indent).Append("    </dict>\n").Append(indent).Append("  </dict>\n");
            }

            sb.Append(indent).Append("</array>\n");
        }

        // Without this a file handed to an iOS app is a copy in its Inbox; with it the app reads the file where it lives.
        if (inPlace)
        {
            sb.Append(indent).Append("<key>LSSupportsOpeningDocumentsInPlace</key>\n").Append(indent).Append("<true/>\n");
        }

        return sb.ToString();
    }

    /// <summary>
    /// The <c>intent-filter</c> elements that make the app offered for its documents: a VIEW intent for a file or content address of each media type
    /// (and an extension pattern for senders that give no type), and SEND and SEND_MULTIPLE for sharing one.
    /// </summary>
    internal static string AndroidDocumentFilters(IReadOnlyList<DocType> types)
    {
        var sb = new StringBuilder();
        foreach (var mime in MimeTypes(types))
        {
            var m = SecurityElement.Escape(mime);
            foreach (var scheme in new[] { "content", "file" })
            {
                sb.Append("      <intent-filter><action android:name='android.intent.action.VIEW'/><category android:name='android.intent.category.DEFAULT'/><category android:name='android.intent.category.BROWSABLE'/><data android:scheme='")
                  .Append(scheme).Append("' android:mimeType='").Append(m).Append("'/></intent-filter>\n");
            }

            sb.Append("      <intent-filter><action android:name='android.intent.action.SEND'/><action android:name='android.intent.action.SEND_MULTIPLE'/><category android:name='android.intent.category.DEFAULT'/><data android:mimeType='")
              .Append(m).Append("'/></intent-filter>\n");
        }

        return sb.ToString();
    }

    /// <summary>The <c>uap3:FileTypeAssociation</c> extensions of an MSIX manifest (the <c>windows.fileTypeAssociation</c> category); empty with no types. The Parameters make the program start with the file's path as its argument.</summary>
    internal static string MsixFileTypes(IReadOnlyList<DocType> types, string indent)
    {
        if (types.Count == 0)
        {
            return "";
        }

        static string X(string s) => SecurityElement.Escape(s) ?? "";
        var sb = new StringBuilder();
        var n = 0;
        foreach (var t in types)
        {
            n++;
            // The association's name is a lower-case token, unique in the package.
            sb.Append(indent).Append("<uap3:Extension Category=\"windows.fileTypeAssociation\"><uap3:FileTypeAssociation Name=\"ft").Append(n.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('-')
              .Append(new string([.. t.Extension.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant)])).Append("\" Parameters=\"&quot;%1&quot;\">")
              .Append("<uap:DisplayName>").Append(X(t.Description)).Append("</uap:DisplayName>")
              .Append("<uap:SupportedFileTypes><uap:FileType ContentType=\"").Append(X(t.MimeType)).Append("\">.").Append(X(t.Extension)).Append("</uap:FileType></uap:SupportedFileTypes>")
              .Append("</uap3:FileTypeAssociation></uap3:Extension>\n");
        }

        return sb.ToString();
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

    /// <summary>The <c>MimeType</c> line of a desktop entry (Desktop Entry and Shared MIME-info specifications: a scheme handler is <c>x-scheme-handler/NAME</c>, a file type its media type); empty with neither.</summary>
    internal static string DesktopMimeType(IReadOnlyList<string> schemes, IReadOnlyList<DocType>? documents = null)
    {
        var all = schemes.Select(s => "x-scheme-handler/" + s).Concat(MimeTypes(documents ?? [])).ToList();
        return all.Count == 0 ? "" : "MimeType=" + string.Concat(all.Select(m => m + ";")) + "\n";
    }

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

    /// <summary>The types the desktop entry becomes the default handler of: its schemes, and the media types the app defines itself (a type like text/plain keeps its owner).</summary>
    internal static IReadOnlyList<string> LinuxDefaultMimes(IReadOnlyList<string> schemes, IReadOnlyList<DocType> documents) =>
        [.. schemes.Select(s => "x-scheme-handler/" + s), .. documents.Where(d => d.Defines).Select(d => d.MimeType).Distinct(StringComparer.Ordinal)];

    /// <summary>Makes the desktop entry the user's default handler of each type, replacing an earlier default of this app only in the sense that the line is rewritten.</summary>
    internal static void SetLinuxDefaults(string path, string desktopId, IReadOnlyList<string> mimes)
    {
        if (mimes.Count == 0)
        {
            return;
        }

        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
        foreach (var m in mimes)
        {
            lines = SetDefault(lines, m, desktopId);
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
            if (at > 0 && section is "[Default Applications]" or "[Added Associations]")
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
