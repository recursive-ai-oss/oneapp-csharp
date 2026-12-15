using OneUI.Components;

namespace OneApp;

/// <summary>
/// A change of a component that the page refused because of its value: an attribute, text or style value longer than the document's limit, too many attributes on
/// an element, a name the document cannot hold, a scroll alignment or offset that is not one. The page keeps what it had (the attribute stays as it was, or absent),
/// and the rest of the commit is applied (see <see cref="AppHost.ChangeRejected"/>).
/// </summary>
public sealed class ChangeRejectedEventArgs : EventArgs
{
    internal ChangeRejectedEventArgs(ChangeKind kind, int node, string? name, int valueLength, string limit, string message)
    {
        Kind = kind;
        Node = node;
        Name = name;
        ValueLength = valueLength;
        Limit = limit;
        Message = message;
    }

    /// <summary>What the component asked for.</summary>
    public ChangeKind Kind { get; }

    /// <summary>The component model's id of the element or text node the change was for.</summary>
    public int Node { get; }

    /// <summary>The attribute, style property, class or DOM property the change was for; null for text and for a change that has none.</summary>
    public string? Name { get; }

    /// <summary>The length, in UTF-16 characters, of the value that was refused; 0 when the change had none. The value itself is never kept.</summary>
    public int ValueLength { get; }

    /// <summary>
    /// The limit that was hit: the name of a document limit such as <c>MaxValueLength</c>, <c>MaxAttributesPerElement</c>, <c>MaxNodes</c> or <c>MaxDepth</c>;
    /// <c>InvalidValue</c> for a value that is not of the kind the change needs (a scroll alignment); otherwise the DOM's name for the failure, such as
    /// <c>InvalidCharacterError</c>.
    /// </summary>
    public string Limit { get; }

    /// <summary>A sentence that says what was refused and why; it holds no part of the value.</summary>
    public string Message { get; }
}
