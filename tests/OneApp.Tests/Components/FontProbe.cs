using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Lines of the same 27 characters in different font families, to measure which face each family resolves to.</summary>
public partial class FontProbe
{
    public ElementRef Mono { get; } = new();

    public ElementRef Sans { get; } = new();

    public ElementRef Serif { get; } = new();

    public ElementRef Courier { get; } = new();
}
