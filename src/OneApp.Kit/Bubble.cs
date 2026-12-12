using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One conversational bubble: the surface for chat text, short structured output, a quoted reply or a suggestion. Put a <see cref="BubbleContent"/> in it and, for emoji
/// reactions, a <see cref="BubbleReactions"/>. A bubble sizes to its text, up to 80 % of the row; the <see cref="BubbleVariant.Ghost"/> look takes the whole row. For a full
/// chat row with an avatar, name and time use <see cref="Message"/>.
/// </summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class Bubble
{
    /// <summary>The look of the bubble. Default <see cref="BubbleVariant.Default"/>.</summary>
    [Param]
    public partial BubbleVariant Variant { get; set; }

    /// <summary>Which side of the row the bubble sits on. Default <see cref="ConversationAlign.Start"/>.</summary>
    [Param]
    public partial ConversationAlign Align { get; set; }

    private string VariantName => Variant switch
    {
        BubbleVariant.Secondary => "secondary",
        BubbleVariant.Muted => "muted",
        BubbleVariant.Tinted => "tinted",
        BubbleVariant.Outline => "outline",
        BubbleVariant.Ghost => "ghost",
        BubbleVariant.Destructive => "destructive",
        _ => "default",
    };

    private string AlignName => Align == ConversationAlign.End ? "end" : "start";
}
