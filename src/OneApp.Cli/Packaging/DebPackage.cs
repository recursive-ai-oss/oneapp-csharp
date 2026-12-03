using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OneApp.Cli.Packaging;

/// <summary>What goes into a deb's control file.</summary>
internal sealed record DebControl(
    string Package,
    string Version,
    string Architecture,
    string Maintainer,
    string Description,
    IReadOnlyList<string> Depends,
    IReadOnlyList<string> Recommends,
    string Section = "utils",
    string? Homepage = null);

/// <summary>
/// Writes a Debian binary package as <c>deb(5)</c> describes it: an ar archive of <c>debian-binary</c> ("2.0"), <c>control.tar.gz</c> and
/// <c>data.tar.gz</c>, in that order. Gzip is the one tar compression the base library has; every dpkg reads it.
/// </summary>
internal static class DebPackage
{
    /// <summary>Package names: Debian Policy 5.6.1, lower-case letters, digits, '+', '-', '.', at least two characters, starting with an alphanumeric.</summary>
    public static string PackageName(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            sb.Append(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '+' or '.' ? c : '-');
        }

        var s = sb.ToString().Trim('-', '.', '+');
        return s.Length >= 2 && char.IsAsciiLetterOrDigit(s[0]) ? s : throw new CliException("bad_package_name", $"Cannot make a Debian package name from '{text}'; set <OneAppPackageName>.", 2);
    }

    /// <summary>Policy 5.6.12: starts with a digit, then letters, digits and . + ~ - :.</summary>
    public static void CheckVersion(string v)
    {
        if (v.Length == 0 || !char.IsAsciiDigit(v[0]) || v.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '~' or '-' or ':')))
        {
            throw new CliException("bad_version", $"'{v}' is not a Debian version: it must start with a digit and use only letters, digits and . + ~ - : (set <OneAppVersion>).", 2);
        }
    }

    public static string ControlText(DebControl c, long installedSizeKib)
    {
        var sb = new StringBuilder();
        sb.Append("Package: ").Append(c.Package).Append('\n');
        sb.Append("Version: ").Append(c.Version).Append('\n');
        sb.Append("Architecture: ").Append(c.Architecture).Append('\n');
        sb.Append("Maintainer: ").Append(QuoteContact(OneLine(c.Maintainer))).Append('\n');
        sb.Append("Installed-Size: ").Append(installedSizeKib.ToString(CultureInfo.InvariantCulture)).Append('\n');
        if (c.Depends.Count > 0)
        {
            sb.Append("Depends: ").Append(string.Join(", ", c.Depends)).Append('\n');
        }

        if (c.Recommends.Count > 0)
        {
            sb.Append("Recommends: ").Append(string.Join(", ", c.Recommends)).Append('\n');
        }

        sb.Append("Section: ").Append(c.Section).Append('\n');
        sb.Append("Priority: optional\n");
        if (c.Homepage is { Length: > 0 })
        {
            sb.Append("Homepage: ").Append(OneLine(c.Homepage)).Append('\n');
        }

        // deb-control(5): the first line is the synopsis; a continuation line starts with a space, and a blank one is written " .".
        var lines = c.Description.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        sb.Append("Description: ").Append(lines[0]).Append('\n');
        foreach (var l in lines.Skip(1))
        {
            sb.Append(' ').Append(l.Length == 0 ? "." : l).Append('\n');
        }

        return sb.ToString();
    }

    public static void Write(string path, DebControl control, IReadOnlyList<PackageEntry> files, long mtime)
    {
        var data = PackageEntry.WithParents(files);
        long installed = data.Where(e => e.Kind == EntryKind.File).Sum(e => e.Length);
        var installedKib = (installed + 1023) / 1024;

        var md5 = new StringBuilder();
        foreach (var e in data.Where(e => e.Kind == EntryKind.File))
        {
            using var s = e.OpenRead();
            md5.Append(Convert.ToHexStringLower(Md5.Hash(s))).Append("  ").Append(e.Path).Append('\n');
        }

        var ctl = new List<PackageEntry>
        {
            PackageEntry.Bytes("control", Encoding.UTF8.GetBytes(ControlText(control, installedKib))),
            PackageEntry.Bytes("md5sums", Encoding.UTF8.GetBytes(md5.ToString())),
        };

        using var controlTar = TarGz(ctl, mtime);
        using var dataTar = TarGz(data, mtime);
        using var output = File.Create(path);
        output.Write("!<arch>\n"u8);
        ArMember(output, "debian-binary", new MemoryStream("2.0\n"u8.ToArray()), mtime);
        ArMember(output, "control.tar.gz", controlTar, mtime);
        ArMember(output, "data.tar.gz", dataTar, mtime);
    }

    private static FileStream TarGz(IEnumerable<PackageEntry> entries, long mtime)
    {
        var file = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);
        using (var gz = new GZipStream(file, CompressionLevel.Optimal, leaveOpen: true))
        {
            var tar = new TarWriter(gz, mtime);
            foreach (var e in entries)
            {
                tar.Write(e);
            }

            tar.Finish();
        }

        file.Position = 0;
        return file;
    }

    // ar(5) as dpkg uses it: a 60-byte header per member, data padded to an even length with '\n'.
    internal static void ArMember(Stream output, string name, Stream content, long mtime)
    {
        if (name.Length > 15)
        {
            throw new ArgumentException("ar member names over 15 characters need the extended table, which a deb never uses.", nameof(name));
        }

        var header = new StringBuilder();
        header.Append((name + "/").PadRight(16));
        header.Append(mtime.ToString(CultureInfo.InvariantCulture).PadRight(12));
        header.Append("0".PadRight(6)).Append("0".PadRight(6)).Append("100644".PadRight(8));
        header.Append(content.Length.ToString(CultureInfo.InvariantCulture).PadRight(10));
        header.Append("`\n");
        output.Write(Encoding.ASCII.GetBytes(header.ToString()));
        content.CopyTo(output);
        if (content.Length % 2 == 1)
        {
            output.WriteByte((byte)'\n');
        }
    }

    /// <summary>
    /// Writes <c>Name &lt;address&gt;</c> the way Debian Policy 5.6.2 wants it: a name with a comma or another RFC 822 special character is quoted, since
    /// an unquoted comma reads as two contacts. A name that is already quoted, or has none, is left as it is.
    /// </summary>
    private static readonly System.Buffers.SearchValues<char> Rfc822Specials = System.Buffers.SearchValues.Create("()<>@,;:\\.[]");

    internal static string QuoteContact(string contact)
    {
        var lt = contact.IndexOf('<', StringComparison.Ordinal);
        if (lt <= 0)
        {
            return contact;
        }

        var name = contact[..lt].Trim();
        if (name.Length == 0 || name[0] == '"' || name.AsSpan().IndexOfAny(Rfc822Specials) < 0)
        {
            return contact;
        }

        return "\"" + name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\" " + contact[lt..].Trim();
    }

    private static string OneLine(string s) => s.Replace('\n', ' ').Replace('\r', ' ').Trim();
}
