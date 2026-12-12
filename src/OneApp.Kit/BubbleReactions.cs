using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A pill of emoji, or small buttons, that overlaps the edge of its <see cref="Bubble"/>. Leave vertical room between bubbles for the overlap. Give the row
/// an <c>aria-label</c> (<c>role="img"</c> is set for you) so a screen reader says it once instead of reading each glyph.
/// </summary>
/// <remarks>All members are for the UI thread.</remarks>
public partial class BubbleReactions
{
    /// <summary>The bubble edge the row sits on. Default <see cref="ReactionSide.Bottom"/>.</summary>
    [Param]
    public partial ReactionSide Side { get; set; }

    /// <summary>Which end of the edge the row sits at. Default <see cref="ConversationAlign.End"/>.</summary>
    [Param]
    public partial ConversationAlign Align { get; set; }

    /// <summary>Creates a row on the bottom edge, at the end.</summary>
    public BubbleReactions() => Align = ConversationAlign.End;
}
