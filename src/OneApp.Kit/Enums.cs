namespace OneApp.Kit;

/// <summary>The look of a <see cref="Button"/>.</summary>
public enum ButtonVariant
{
    /// <summary>Solid, in the primary colour.</summary>
    Default,

    /// <summary>Solid, in the quieter secondary colour.</summary>
    Secondary,

    /// <summary>Tinted with the destructive colour, for actions that delete or discard.</summary>
    Destructive,

    /// <summary>A border and the page background.</summary>
    Outline,

    /// <summary>No background until hovered.</summary>
    Ghost,

    /// <summary>Looks like a link: primary-coloured text, underlined on hover.</summary>
    Link,
}

/// <summary>The size of a <see cref="Button"/>. The <c>Icon</c> sizes are square, for a button with one glyph and an <see cref="Button.AriaLabel"/>.</summary>
public enum ButtonSize
{
    /// <summary>32 px high.</summary>
    Default,

    /// <summary>24 px high, 12 px text.</summary>
    Xs,

    /// <summary>28 px high.</summary>
    Sm,

    /// <summary>36 px high.</summary>
    Lg,

    /// <summary>A 32 px square.</summary>
    Icon,

    /// <summary>A 24 px square.</summary>
    IconXs,

    /// <summary>A 28 px square.</summary>
    IconSm,

    /// <summary>A 36 px square.</summary>
    IconLg,
}

/// <summary>The look of a <see cref="Badge"/>.</summary>
public enum BadgeVariant
{
    /// <summary>Solid, in the primary colour.</summary>
    Default,

    /// <summary>Solid, in the secondary colour.</summary>
    Secondary,

    /// <summary>Tinted with the destructive colour.</summary>
    Destructive,

    /// <summary>A border and no fill.</summary>
    Outline,

    /// <summary>No fill until hovered.</summary>
    Ghost,

    /// <summary>Primary-coloured text.</summary>
    Link,
}

/// <summary>The direction of a <see cref="Separator"/> or a <see cref="TabsModel"/>.</summary>
public enum Orientation
{
    /// <summary>Left to right.</summary>
    Horizontal,

    /// <summary>Top to bottom.</summary>
    Vertical,
}

/// <summary>The size of an <see cref="Avatar"/> or a <see cref="Switch"/>.</summary>
public enum ControlSize
{
    /// <summary>The standard size: a 32 px avatar, a 32 by 18 px switch.</summary>
    Default,

    /// <summary>The compact size: a 24 px avatar, a 24 by 14 px switch.</summary>
    Sm,

    /// <summary>The large size: a 40 px avatar. A switch has no large size and treats it as the default.</summary>
    Lg,
}
