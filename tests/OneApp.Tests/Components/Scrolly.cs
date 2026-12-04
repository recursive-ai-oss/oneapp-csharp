using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A scroll container inside another one, with rows of known height, for the scrolling changes.</summary>
public partial class Scrolly
{
    public ElementRef Outer { get; } = new();

    public ElementRef Inner { get; } = new();

    public ElementRef Wide { get; } = new();

    public ElementRef Row0 { get; } = new();

    public ElementRef Row5 { get; } = new();

    public ElementRef Row10 { get; } = new();

    public ElementRef Row19 { get; } = new();
}
