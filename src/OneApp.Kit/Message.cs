using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One row of a conversation: an optional <see cref="MessageAvatar"/> beside a <see cref="MessageContent"/> that holds a <see cref="MessageHeader"/>, the
/// <see cref="Bubble"/> (or any other content) and a <see cref="MessageFooter"/>. <see cref="Align"/> puts the current person's messages on the end side and mirrors the row.
/// </summary>
/// <remarks>The row is presentational: put the conversation's semantics (a <c>role="log"</c>, a list) on the container. All members are for the UI thread.</remarks>
public partial class Message
{
    /// <summary>Which side of the conversation the row sits on. Default <see cref="ConversationAlign.Start"/>.</summary>
    [Param]
    public partial ConversationAlign Align { get; set; }
}
