namespace OneApp.Kit;

/// <summary>The look of a <see cref="Bubble"/>.</summary>
public enum BubbleVariant
{
    /// <summary>A strong bubble in the primary colour, usually the current person's.</summary>
    Default,

    /// <summary>The neutral bubble in the secondary colour.</summary>
    Secondary,

    /// <summary>A quiet bubble in the muted colour.</summary>
    Muted,

    /// <summary>A softer tint of the primary colour.</summary>
    Tinted,

    /// <summary>A bordered bubble on the page background.</summary>
    Outline,

    /// <summary>No frame: text that takes the whole row, for an assistant's reply.</summary>
    Ghost,

    /// <summary>A bubble in the destructive colour, for an error or a failed action.</summary>
    Destructive,
}

/// <summary>Which side of a conversation a <see cref="Bubble"/> or <see cref="Message"/> sits on.</summary>
public enum ConversationAlign
{
    /// <summary>The start of the row (the left in a left-to-right page).</summary>
    Start,

    /// <summary>The end of the row: the current person's messages.</summary>
    End,
}

/// <summary>Where a <see cref="BubbleReactions"/> row sits on its bubble.</summary>
public enum ReactionSide
{
    /// <summary>On the bottom edge.</summary>
    Bottom,

    /// <summary>On the top edge.</summary>
    Top,
}

/// <summary>The look of a <see cref="Marker"/>.</summary>
public enum MarkerVariant
{
    /// <summary>An inline note: status, a system message, an action.</summary>
    Default,

    /// <summary>The same with a line under the row.</summary>
    Border,

    /// <summary>A centred label between two lines, for a date or a section break.</summary>
    Separator,
}

/// <summary>The upload lifecycle an <see cref="Attachment"/> shows.</summary>
public enum AttachmentState
{
    /// <summary>Chosen, not sent yet.</summary>
    Idle,

    /// <summary>Being sent.</summary>
    Uploading,

    /// <summary>Sent and being processed.</summary>
    Processing,

    /// <summary>Failed: drawn in the destructive colour.</summary>
    Error,

    /// <summary>Finished, or a file that was never an upload.</summary>
    Done,
}

/// <summary>The size of an <see cref="Attachment"/>.</summary>
public enum AttachmentSize
{
    /// <summary>The normal size.</summary>
    Default,

    /// <summary>Smaller.</summary>
    Sm,

    /// <summary>The smallest: media and title only.</summary>
    Xs,
}

/// <summary>Whether an <see cref="Attachment"/> lays its media beside or above its text.</summary>
public enum AttachmentOrientation
{
    /// <summary>Media at the start, text after it.</summary>
    Horizontal,

    /// <summary>Media on top, text under it.</summary>
    Vertical,
}

/// <summary>What a <see cref="TraceLine"/> says about its step.</summary>
public enum TraceStatus
{
    /// <summary>Finished.</summary>
    Done,

    /// <summary>In progress: the title is drawn in the foreground colour.</summary>
    Running,

    /// <summary>Failed: drawn in the destructive colour.</summary>
    Error,

    /// <summary>Not started: drawn dimmed.</summary>
    Pending,
}

/// <summary>The text direction a <see cref="DirectionProvider"/> sets.</summary>
public enum TextDirection
{
    /// <summary>Left to right.</summary>
    Ltr,

    /// <summary>Right to left, for Arabic, Hebrew and Persian.</summary>
    Rtl,
}
