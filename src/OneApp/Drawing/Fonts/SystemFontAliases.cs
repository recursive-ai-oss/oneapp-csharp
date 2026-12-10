using System.Diagnostics.CodeAnalysis;
using OneRender.Fonts;
using OneRender.Text;

namespace OneApp.Rendering;

/// <summary>
/// Family aliases for a page: the generic keywords that name the platform's own fonts (<c>system-ui</c>, <c>ui-sans-serif</c>, <c>ui-serif</c>,
/// <c>ui-monospace</c>, <c>emoji</c>, <c>math</c>, <c>fangsong</c>) map to the installed family chosen for them, and everything else, or a keyword
/// whose fonts are not installed, maps as the packaged fonts do, so a system without those fonts draws as it always did.
/// </summary>
internal sealed class SystemFontAliases : IFontFamilyAliases
{
    private readonly SystemFontIndex? _system;

    /// <summary>Creates the aliases.</summary>
    /// <param name="system">The installed fonts, or null for the packaged fonts only.</param>
    public SystemFontAliases(SystemFontIndex? system) => _system = system;

    /// <inheritdoc />
    public bool TryResolve(ReadOnlySpan<char> name, [NotNullWhen(true)] out string? family)
    {
        if (_system is not null && IsSystemKeyword(name) && _system.GenericFamily(name.ToString()) is { } installed)
        {
            family = installed;
            return true;
        }

        return DefaultFonts.TryResolveFamily(name, out family);
    }

    private static bool IsSystemKeyword(ReadOnlySpan<char> name) =>
        name.Equals("system-ui", StringComparison.OrdinalIgnoreCase) || name.Equals("ui-sans-serif", StringComparison.OrdinalIgnoreCase)
        || name.Equals("ui-serif", StringComparison.OrdinalIgnoreCase) || name.Equals("ui-monospace", StringComparison.OrdinalIgnoreCase)
        || name.Equals("emoji", StringComparison.OrdinalIgnoreCase) || name.Equals("math", StringComparison.OrdinalIgnoreCase)
        || name.Equals("fangsong", StringComparison.OrdinalIgnoreCase);
}
