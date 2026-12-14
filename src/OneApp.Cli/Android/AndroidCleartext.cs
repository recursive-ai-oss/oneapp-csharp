using System.Security;
using System.Text;

namespace OneApp.Cli.Android;

/// <summary>
/// The <c>OneAppAndroidCleartext</c> property: whether the app may use plain <c>http:</c>. Android blocks it by default from target SDK 28; an app lifts that either
/// everywhere (<c>usesCleartextTraffic</c>) or for named hosts through a network security configuration.
/// </summary>
internal sealed record AndroidCleartext(bool Everywhere, IReadOnlyList<string> Hosts)
{
    /// <summary>The resource name (without extension) of the generated network security configuration.</summary>
    internal const string ConfigName = "oneapp_network_security_config";

    internal static AndroidCleartext Off { get; } = new(false, []);

    internal bool IsOff => !Everywhere && Hosts.Count == 0;

    /// <summary>Reads the property: empty or <c>false</c> is off, <c>true</c> allows every host, anything else is a <c>;</c>-separated host list.</summary>
    /// <exception cref="CliException">An entry is not a host name, an IP address or <c>*.</c> and a domain.</exception>
    internal static AndroidCleartext Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || string.Equals(value.Trim(), "false", StringComparison.OrdinalIgnoreCase))
        {
            return Off;
        }

        if (string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase))
        {
            return new(true, []);
        }

        var hosts = new List<string>();
        foreach (var entry in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = entry.StartsWith("*.", StringComparison.Ordinal) ? entry[2..] : entry;
            if (name.Length == 0 || name.Length > 253 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ':' or '[' or ']') || name.StartsWith('.'))
            {
                throw new CliException("bad_cleartext", $"OneAppAndroidCleartext has '{entry}', which is not a host. Use true, false, or host names and addresses separated by ';' (for example 10.0.2.2;*.example.com).", 2);
            }

            if (!hosts.Contains(entry, StringComparer.OrdinalIgnoreCase))
            {
                hosts.Add(entry);
            }
        }

        return hosts.Count == 0 ? Off : new(false, hosts);
    }

    /// <summary>
    /// The network security configuration for a host list: everything else keeps the platform's default (no cleartext at target SDK 28 and later). A <c>*.</c> entry covers
    /// the domain and its subdomains, a plain name only itself.
    /// </summary>
    internal string ConfigXml()
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version='1.0' encoding='utf-8'?>\n<network-security-config>\n  <domain-config cleartextTrafficPermitted='true'>\n");
        foreach (var host in Hosts)
        {
            var wild = host.StartsWith("*.", StringComparison.Ordinal);
            sb.Append($"    <domain includeSubdomains='{(wild ? "true" : "false")}'>{SecurityElement.Escape(wild ? host[2..] : host)}</domain>\n");
        }

        sb.Append("  </domain-config>\n</network-security-config>\n");
        return sb.ToString();
    }
}
