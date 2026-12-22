namespace OneApp.Kit;

/// <summary>The look of an <see cref="Item"/>.</summary>
public enum ItemVariant
{
    /// <summary>No border or fill.</summary>
    Default,

    /// <summary>A border.</summary>
    Outline,

    /// <summary>A soft fill.</summary>
    Muted,
}

/// <summary>The size of an <see cref="Item"/>.</summary>
public enum ItemSize
{
    /// <summary>The standard padding.</summary>
    Default,

    /// <summary>Tighter padding for dense lists.</summary>
    Sm,
}

/// <summary>How an <see cref="ItemMedia"/> frames its content.</summary>
public enum ItemMediaVariant
{
    /// <summary>The content as it is.</summary>
    Default,

    /// <summary>A small rounded tile with a border and a fill, for an icon.</summary>
    Icon,

    /// <summary>A 40 px rounded square that crops an image to fit.</summary>
    Image,
}

/// <summary>How an <see cref="EmptyMedia"/> frames its content.</summary>
public enum EmptyMediaVariant
{
    /// <summary>The content as it is, for an illustration or avatars.</summary>
    Default,

    /// <summary>A 32 px tile with a fill, for an icon.</summary>
    Icon,
}

/// <summary>How a <see cref="Field"/> lays out its label, control and description.</summary>
public enum FieldOrientation
{
    /// <summary>The label above the control.</summary>
    Vertical,

    /// <summary>The control and its label side by side; wrap the label and description in a <see cref="FieldContent"/>.</summary>
    Horizontal,

    /// <summary>Vertical in a narrow <see cref="FieldGroup"/> and horizontal in a wide one (28rem, 448 px, and up). Outside a group it stays vertical unless an ancestor is a size container.</summary>
    Responsive,
}

/// <summary>Where an <see cref="InputGroupAddon"/> sits in its <see cref="InputGroup"/>.</summary>
public enum InputGroupAlign
{
    /// <summary>Before the text, on the left.</summary>
    InlineStart,

    /// <summary>After the text, on the right.</summary>
    InlineEnd,

    /// <summary>On its own row above the input.</summary>
    BlockStart,

    /// <summary>On its own row below the input.</summary>
    BlockEnd,
}
