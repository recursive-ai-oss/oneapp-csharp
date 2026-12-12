using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A row that shows one thing: optional media, a title and description, and actions. Use it for list entries, settings rows and cards that are not
/// <see cref="Card"/>s. Put the parts in the order they read: <see cref="ItemMedia"/>, <see cref="ItemContent"/>, <see cref="ItemActions"/>;
/// <see cref="ItemHeader"/> and <see cref="ItemFooter"/> take a full row of their own.
/// </summary>
/// <remarks>
/// Pass <c>on:click</c> (or <c>id</c>, <c>class</c>, <c>data-*</c>, <c>aria-*</c>) on the tag to hook the row; set <see cref="Interactive"/> to give it a hover colour and a pointer cursor.
/// All members are for the UI thread.
/// </remarks>
public partial class Item
{
    /// <summary>The look of the row.</summary>
    [Param]
    public partial ItemVariant Variant { get; set; }

    /// <summary>The padding of the row.</summary>
    [Param]
    public partial ItemSize Size { get; set; }

    /// <summary>Whether the row reacts to the pointer: a hover colour and a pointer cursor. Default false.</summary>
    [Param]
    public partial bool Interactive { get; set; }

    private string VariantName => Variant switch { ItemVariant.Outline => "outline", ItemVariant.Muted => "muted", _ => "default" };

    private string SizeName => Size == ItemSize.Sm ? "sm" : "default";
}
