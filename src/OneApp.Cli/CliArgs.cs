namespace OneApp.Cli;

/// <summary>Positional words, <c>--name value</c> options and <c>-c</c> for <c>--configuration</c>; the words after a bare <c>--</c> are kept for the app.</summary>
internal sealed class CliArgs
{
    private static readonly HashSet<string> Flags = ["headless", "detach", "tcp", "clear", "help", "no-aot", "dmg", "no-notarize", "unpackaged", "android", "debug-key", "ios", "harness", "no-harness", "update-manifest", "force", "text", "hovered", "untagged", "no-print-styles"];

    private readonly Dictionary<string, string> _options = new(StringComparer.Ordinal);
    private readonly HashSet<string> _flags = new(StringComparer.Ordinal);
    private readonly HashSet<string> _read = new(StringComparer.Ordinal);

    public CliArgs(string[] argv)
    {
        for (var i = 0; i < argv.Length; i++)
        {
            var a = argv[i];
            if (a == "--")
            {
                Rest = argv[(i + 1)..];
                break;
            }

            if (a == "-h")
            {
                _flags.Add("help");
            }
            else if (a == "-c")
            {
                // dotnet's own short form of --configuration.
                _options["configuration"] = i + 1 < argv.Length ? argv[++i] : throw new CliException("usage", "-c needs a value (Release or Debug).", 2);
            }
            else if (a.StartsWith("--", StringComparison.Ordinal) && a.Length > 2)
            {
                var name = a[2..];
                if (name.IndexOf('=') is > 0 and var eq)
                {
                    // --name=value is the same as --name value.
                    _options[name[..eq]] = name[(eq + 1)..];
                }
                else if (Flags.Contains(name))
                {
                    _flags.Add(name);
                }
                else if (i + 1 < argv.Length)
                {
                    _options[name] = argv[++i];
                }
                else
                {
                    throw new CliException("usage", $"--{name} needs a value.", 2);
                }
            }
            else
            {
                Positional.Add(a);
            }
        }
    }

    public List<string> Positional { get; } = [];

    public string[] Rest { get; } = [];

    /// <summary>The <c>--name value</c> options as given, for a verb whose arguments come from the app's own schema.</summary>
    public IReadOnlyDictionary<string, string> Options => _options;

    /// <summary>The names of the flags as given.</summary>
    public IReadOnlyCollection<string> FlagNames => _flags;

    /// <summary>Marks every option and flag as read, for a command that checks them itself.</summary>
    public void ReadAll()
    {
        _read.UnionWith(_options.Keys);
        _read.UnionWith(_flags);
    }

    /// <summary>The first option or flag no one asked for, or null. A typo or another command's option is then an error instead of being ignored.</summary>
    public string? Unread() => _options.Keys.Concat(_flags).FirstOrDefault(n => !_read.Contains(n));

    /// <summary>The first option or flag whose name is not in <paramref name="known"/>, or null.</summary>
    public string? Unknown(IReadOnlySet<string> known) => _options.Keys.Concat(_flags).FirstOrDefault(n => !known.Contains(n));

    public bool Flag(string name)
    {
        _read.Add(name);
        return _flags.Contains(name);
    }

    public string? Option(string name)
    {
        _read.Add(name);
        return _options.GetValueOrDefault(name);
    }

    public int? Int(string name)
    {
        var s = Option(name);
        if (s is null)
        {
            return null;
        }

        return int.TryParse(s, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? v
            : throw new CliException("usage", $"--{name} must be a whole number (got '{s}').", 2);
    }

    /// <summary>The single word after the command, or a usage error naming what it should be.</summary>
    public string Word(int position, string what) =>
        Positional.Count > position ? Positional[position] : throw new CliException("usage", $"Missing {what}.", 2);
}
