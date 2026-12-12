using System.Globalization;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace OneApp.Cli.Packaging;

/// <summary>What the manifest of an MSIX package says about the app.</summary>
/// <param name="IdentityName">The package identity name: letters, digits, dot and dash, 3 to 50 characters.</param>
/// <param name="Publisher">The publisher, an X.500 name such as <c>CN=Example</c>. It must equal the subject of the certificate that signs the package.</param>
/// <param name="Version">Four numbers, <c>1.2.3.0</c>.</param>
/// <param name="Architecture"><c>x64</c> or <c>arm64</c>.</param>
/// <param name="DisplayName">The name shown in the Start menu.</param>
/// <param name="PublisherDisplayName">The publisher's name shown in the installer.</param>
/// <param name="Description">The tooltip text.</param>
/// <param name="Executable">The program's path inside the package.</param>
/// <param name="LogoPath">The PNG used for every logo slot, or null for a plain placeholder-free manifest without a logo (the package then does not install).</param>
/// <param name="UrlSchemes">Schemes whose links start the app (the <c>windows.protocol</c> extension), or null.</param>
/// <param name="DocumentTypes">File types the app opens (the <c>windows.fileTypeAssociation</c> extension), or null.</param>
internal sealed record MsixManifest(
    string IdentityName, string Publisher, string Version, string Architecture, string DisplayName, string PublisherDisplayName, string Description, string Executable, string LogoPath, IReadOnlyList<string>? UrlSchemes = null,
    IReadOnlyList<Declarations.DocType>? DocumentTypes = null);

/// <summary>
/// Writes an MSIX package (an Open Packaging Conventions zip) from a folder of files: the manifest, the block map that lists a SHA-256 for
/// every 64 KiB of every file, and the content types. Files are stored uncompressed, which the format allows, so the block map needs no
/// compressed sizes. Windows installs only signed packages; <see cref="MsixSigner"/> adds the signature afterwards, with the certificate
/// the person who ships the app owns.
/// </summary>
internal static class MsixPackage
{
    private const int BlockSize = 65536;
    private const string ManifestName = "AppxManifest.xml";
    private const string BlockMapName = "AppxBlockMap.xml";
    private const string ContentTypesName = "[Content_Types].xml";

    internal static void CheckIdentityName(string name)
    {
        if (name.Length is < 3 or > 50 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-') || name[0] is '.' or '-' || name[^1] == '.')
        {
            throw new CliException("bad_identity", $"'{name}' cannot be an MSIX identity name: use 3 to 50 letters, digits, '.' and '-' (set <OneAppId> to a reverse-domain name).", 2);
        }
    }

    /// <summary>The four-number version MSIX wants, from a one to four number version; the last number is 0 (the Store reserves it).</summary>
    internal static string FourPartVersion(string version)
    {
        var core = version.Split('-', '+')[0];
        var parts = core.Split('.');
        if (parts.Length is < 1 or > 4 || parts.Any(p => !ushort.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            throw new CliException("bad_version", $"'{version}' is not a version MSIX accepts: use up to four numbers 0 to 65535, such as 1.2.3.", 2);
        }

        var list = parts.ToList();
        while (list.Count < 4)
        {
            list.Add("0");
        }

        return string.Join('.', list);
    }

    internal static string Manifest(MsixManifest m)
    {
        static string E(string s) => SecurityElement.Escape(s) ?? "";
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
        sb.Append("<Package xmlns=\"http://schemas.microsoft.com/appx/manifest/foundation/windows10\" xmlns:uap=\"http://schemas.microsoft.com/appx/manifest/uap/windows10\" xmlns:uap3=\"http://schemas.microsoft.com/appx/manifest/uap/windows10/3\" xmlns:rescap=\"http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities\" IgnorableNamespaces=\"uap rescap\">\n");
        sb.Append("  <Identity Name=\"").Append(E(m.IdentityName)).Append("\" Publisher=\"").Append(E(m.Publisher)).Append("\" Version=\"").Append(E(m.Version)).Append("\" ProcessorArchitecture=\"").Append(E(m.Architecture)).Append("\" />\n");
        sb.Append("  <Properties>\n");
        sb.Append("    <DisplayName>").Append(E(m.DisplayName)).Append("</DisplayName>\n");
        sb.Append("    <PublisherDisplayName>").Append(E(m.PublisherDisplayName)).Append("</PublisherDisplayName>\n");
        sb.Append("    <Logo>").Append(E(m.LogoPath)).Append("</Logo>\n");
        sb.Append("  </Properties>\n");
        sb.Append("  <Dependencies>\n");
        sb.Append("    <TargetDeviceFamily Name=\"Windows.Desktop\" MinVersion=\"10.0.17763.0\" MaxVersionTested=\"10.0.26100.0\" />\n");
        sb.Append("  </Dependencies>\n");
        sb.Append("  <Resources>\n    <Resource Language=\"en-us\" />\n  </Resources>\n");
        sb.Append("  <Applications>\n");
        sb.Append("    <Application Id=\"App\" Executable=\"").Append(E(m.Executable)).Append("\" EntryPoint=\"Windows.FullTrustApplication\">\n");
        sb.Append("      <uap:VisualElements DisplayName=\"").Append(E(m.DisplayName)).Append("\" Description=\"").Append(E(m.Description)).Append("\" BackgroundColor=\"transparent\" Square150x150Logo=\"").Append(E(m.LogoPath)).Append("\" Square44x44Logo=\"").Append(E(m.LogoPath)).Append("\" />\n");
        if (m.UrlSchemes is { Count: > 0 } || m.DocumentTypes is { Count: > 0 })
        {
            sb.Append("      <Extensions>\n");
            // A link with one of these schemes starts the app with the link as its argument (Application manifest, windows.protocol).
            foreach (var scheme in m.UrlSchemes ?? [])
            {
                sb.Append("        <uap:Extension Category=\"windows.protocol\"><uap:Protocol Name=\"").Append(E(scheme)).Append("\"><uap:DisplayName>").Append(E(m.DisplayName)).Append("</uap:DisplayName></uap:Protocol></uap:Extension>\n");
            }

            // Opening a file from the shell starts the program with the file's path as its argument: the Parameters of a uap3 file type association.
            sb.Append(Declarations.MsixFileTypes(m.DocumentTypes ?? [], "        "));
            sb.Append("      </Extensions>\n");
        }

        sb.Append("    </Application>\n");
        sb.Append("  </Applications>\n");
        sb.Append("  <Capabilities>\n    <rescap:Capability Name=\"runFullTrust\" />\n  </Capabilities>\n");
        sb.Append("</Package>\n");
        return sb.ToString();
    }

    /// <summary>The content types part: every extension in the package, with the manifest and block map overridden.</summary>
    internal static string ContentTypes(IEnumerable<string> names, bool signature = false)
    {
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["png"] = "image/png", ["xml"] = "application/xml", ["dll"] = "application/x-msdownload", ["exe"] = "application/x-msdownload",
            ["json"] = "application/json", ["txt"] = "text/plain", ["ico"] = "image/x-icon", ["svg"] = "image/svg+xml", ["ttf"] = "application/x-font-ttf",
            ["otf"] = "application/x-font-opentype", ["woff2"] = "font/woff2", ["html"] = "text/html", ["css"] = "text/css", ["js"] = "text/javascript",
        };
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n");
        var extensions = names.Select(n => Path.GetExtension(n).TrimStart('.')).Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
        foreach (var ext in extensions)
        {
            sb.Append("  <Default Extension=\"").Append(SecurityElement.Escape(ext)).Append("\" ContentType=\"").Append(known.GetValueOrDefault(ext, "application/octet-stream")).Append("\" />\n");
        }

        sb.Append("  <Override PartName=\"/AppxManifest.xml\" ContentType=\"application/vnd.ms-appx.manifest+xml\" />\n");
        sb.Append("  <Override PartName=\"/AppxBlockMap.xml\" ContentType=\"application/vnd.ms-appx.blockmap+xml\" />\n");
        if (signature)
        {
            sb.Append("  <Override PartName=\"/AppxSignature.p7x\" ContentType=\"application/vnd.ms-appx.signature\" />\n");
        }

        sb.Append("</Types>\n");
        return sb.ToString();
    }

    /// <summary>The names inside the zip: forward slashes, with characters outside the URI-safe set percent-encoded as the format requires.</summary>
    internal static string PartName(string path)
    {
        var sb = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(path.Replace('\\', '/')))
        {
            var c = (char)b;
            if (b < 0x80 && (char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '/' or '!' or '$' or '&' or '\'' or '(' or ')' or '*' or ',' or ';' or '=' or ':' or '@'))
            {
                sb.Append(c);
            }
            else
            {
                sb.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return sb.ToString();
    }

    /// <summary>Writes the package. <paramref name="files"/> are the app's files by path inside the package; the manifest is made from <paramref name="manifest"/>.</summary>
    internal static void Write(string file, MsixManifest manifest, IReadOnlyList<(string Path, string Source)> files, byte[]? logo, DateTime time, bool reserveSignature = false)
    {
        var parts = new List<(string Name, Func<Stream> Open, long Length)>();
        foreach (var (path, source) in files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            var src = source;
            parts.Add((PartName(path), () => File.OpenRead(src), new FileInfo(src).Length));
        }

        if (logo is not null)
        {
            parts.Add((PartName(manifest.LogoPath), () => new MemoryStream(logo, false), logo.Length));
        }

        var manifestBytes = new UTF8Encoding(false).GetBytes(Manifest(manifest));
        var contentTypes = new UTF8Encoding(false).GetBytes(ContentTypes(parts.Select(p => p.Name).Append(ManifestName).Append(BlockMapName), reserveSignature));
        var blockMap = new UTF8Encoding(false).GetBytes(BlockMap(parts.Select(p => (p.Name, p.Open, p.Length)).Append((ManifestName, (Func<Stream>)(() => new MemoryStream(manifestBytes, false)), (long)manifestBytes.Length))));

        using var output = new FileStream(file, FileMode.Create, FileAccess.Write);
        var zip = new StoredZip(output, time);
        // The order the format's tooling uses: the manifest and block map are found by name, so only [Content_Types].xml has to be present.
        foreach (var (name, open, _) in parts)
        {
            using var s = open();
            zip.Add(name, s);
        }

        zip.Add(ManifestName, new MemoryStream(manifestBytes, false));
        zip.Add(BlockMapName, new MemoryStream(blockMap, false));
        zip.Add(ContentTypesName, new MemoryStream(contentTypes, false));
        zip.Finish();
    }

    /// <summary>The block map: for each file its size, the size of its local zip header and the SHA-256 of each 64 KiB block of its contents.</summary>
    internal static string BlockMap(IEnumerable<(string Name, Func<Stream> Open, long Length)> files)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        sb.Append("<BlockMap xmlns=\"http://schemas.microsoft.com/appx/2010/blockmap\" HashMethod=\"http://www.w3.org/2001/04/xmlenc#sha256\">\n");
        foreach (var (name, open, length) in files)
        {
            var lfh = StoredZip.LocalHeaderSize(name);
            sb.Append("  <File Name=\"").Append(SecurityElement.Escape(Uri.UnescapeDataString(name).Replace('/', '\\'))).Append("\" Size=\"").Append(length.ToString(CultureInfo.InvariantCulture)).Append("\" LfhSize=\"").Append(lfh.ToString(CultureInfo.InvariantCulture)).Append("\">\n");
            using var stream = open();
            var buffer = new byte[BlockSize];
            while (true)
            {
                var read = 0;
                while (read < BlockSize)
                {
                    var n = stream.Read(buffer, read, BlockSize - read);
                    if (n == 0)
                    {
                        break;
                    }

                    read += n;
                }

                if (read == 0)
                {
                    break;
                }

                sb.Append("    <Block Hash=\"").Append(Convert.ToBase64String(SHA256.HashData(buffer.AsSpan(0, read)))).Append("\" />\n");
                if (read < BlockSize)
                {
                    break;
                }
            }

            sb.Append("  </File>\n");
        }

        sb.Append("</BlockMap>\n");
        return sb.ToString();
    }
}

/// <summary>A zip writer for stored (uncompressed) entries of known size, with 32-bit sizes and no data descriptors.</summary>
internal sealed class StoredZip
{
    private static readonly uint[] Crc = MakeTable();
    private readonly Stream _out;
    private readonly ushort _dosTime, _dosDate;
    private readonly List<(byte[] Name, uint Crc, uint Size, uint Offset)> _entries = [];

    public StoredZip(Stream output, DateTime time)
    {
        _out = output;
        var t = time.ToUniversalTime();
        var year = Math.Max(1980, t.Year);
        _dosTime = (ushort)((t.Hour << 11) | (t.Minute << 5) | (t.Second / 2));
        _dosDate = (ushort)(((year - 1980) << 9) | (t.Month << 5) | t.Day);
    }

    /// <summary>The CRC-32 a zip header carries.</summary>
    internal static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc = Crc[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFF;
    }

    internal static int LocalHeaderSize(string name) => 30 + Encoding.UTF8.GetByteCount(name);

    public void Add(string name, Stream data)
    {
        var bytes = Encoding.UTF8.GetBytes(name);
        if (data.Length > uint.MaxValue - 1 || _out.Position > uint.MaxValue - 1)
        {
            throw new CliException("too_large", "A package over 4 GB is not supported.", 1);
        }

        // The checksum has to be in the header, so the data is read twice: once for it, once to copy.
        uint crc = 0xFFFFFFFF;
        var buffer = new byte[81920];
        int n;
        while ((n = data.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (var i = 0; i < n; i++)
            {
                crc = Crc[(crc ^ buffer[i]) & 0xFF] ^ (crc >> 8);
            }
        }

        crc ^= 0xFFFFFFFF;
        data.Position = 0;
        var offset = (uint)_out.Position;
        var size = (uint)data.Length;
        Span<byte> h = stackalloc byte[30];
        Put32(h, 0, 0x04034b50);
        Put16(h, 4, 20);
        Put16(h, 6, 0x0800); // UTF-8 names
        Put16(h, 8, 0); // stored
        Put16(h, 10, _dosTime);
        Put16(h, 12, _dosDate);
        Put32(h, 14, crc);
        Put32(h, 18, size);
        Put32(h, 22, size);
        Put16(h, 26, (ushort)bytes.Length);
        Put16(h, 28, 0);
        _out.Write(h);
        _out.Write(bytes);
        data.CopyTo(_out);
        _entries.Add((bytes, crc, size, offset));
    }

    public void Finish()
    {
        var start = (uint)_out.Position;
        Span<byte> h = stackalloc byte[46];
        foreach (var (name, crc, size, offset) in _entries)
        {
            h.Clear();
            Put32(h, 0, 0x02014b50);
            Put16(h, 4, 20);
            Put16(h, 6, 20);
            Put16(h, 8, 0x0800);
            Put16(h, 10, 0);
            Put16(h, 12, _dosTime);
            Put16(h, 14, _dosDate);
            Put32(h, 16, crc);
            Put32(h, 20, size);
            Put32(h, 24, size);
            Put16(h, 28, (ushort)name.Length);
            Put32(h, 42, offset);
            _out.Write(h);
            _out.Write(name);
        }

        var length = (uint)_out.Position - start;
        Span<byte> e = stackalloc byte[22];
        Put32(e, 0, 0x06054b50);
        Put16(e, 8, (ushort)_entries.Count);
        Put16(e, 10, (ushort)_entries.Count);
        Put32(e, 12, length);
        Put32(e, 16, start);
        _out.Write(e);
    }

    private static void Put16(Span<byte> b, int at, ushort v) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b[at..], v);

    private static void Put32(Span<byte> b, int at, uint v) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b[at..], v);

    private static uint[] MakeTable()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            t[i] = c;
        }

        return t;
    }
}
