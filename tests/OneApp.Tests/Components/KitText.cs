using OneApp.Kit;

namespace OneApp.Tests;

/// <summary>Kit components that carry text, to read which of them are selectable.</summary>
public partial class KitText
{
    public TabsModel Tab { get; } = new("one");

    public SelectModel Fruit { get; } = new("");

    public MenuModel Account { get; } = new();

    public ToastModel Messages { get; } = new();
}
