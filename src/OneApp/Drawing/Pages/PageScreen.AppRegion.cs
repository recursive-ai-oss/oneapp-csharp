using OneRender.Style;

namespace OneApp.Rendering;

// Which part of the page a frameless window's title bar is: the app-region extension (see docs/window.md).
internal sealed partial class PageScreen
{
    /// <summary>What a point of the page is for, as far as moving the window goes: the nearest element at or above it that names a region wins.</summary>
    internal AppRegion AppRegionAt(float x, float y)
    {
        if (Interactive is not { } p)
        {
            return AppRegion.None;
        }

        var hit = p.ElementFromPoint(x / _scale, y / _scale);
        if (hit.IsNull)
        {
            return AppRegion.None;
        }

        var styled = p.Page.Styled.FindBySource(hit.Index);
        if (!styled.IsValid)
        {
            return AppRegion.None;
        }

        // `app-region` and `-webkit-app-region` are read first, so a stylesheet that uses them starts working as soon as the engine computes them;
        // the custom property `--app-region` is what the markup compiler and the engine accept today, and it inherits as the region does.
        foreach (var name in (ReadOnlySpan<string>)["app-region", "-webkit-app-region", "--app-region"])
        {
            switch (ComputedStyleSerializer.Get(styled, name)?.Trim())
            {
                case "drag":
                    return AppRegion.Drag;
                case "no-drag":
                    return AppRegion.NoDrag;
            }
        }

        return AppRegion.None;
    }
}

/// <summary>The value of <c>app-region</c> at a point.</summary>
internal enum AppRegion : byte
{
    /// <summary>The page's own: clicks go to it.</summary>
    None,

    /// <summary>A title bar: pressing here moves the window.</summary>
    Drag,

    /// <summary>A control inside a title bar: clicks go to it.</summary>
    NoDrag,
}
