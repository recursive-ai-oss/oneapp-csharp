namespace OneApp;

/// <summary>What an app answers when a page asks for the HTML document of an <c>iframe</c>, <c>object</c> or <c>embed</c> (see <see cref="AppOptions.Documents"/>).</summary>
public enum DocumentAccess
{
    /// <summary>Leave it to the built-in rule: files inside the page's own folder (the app's content root by default) are read, everything else is refused.</summary>
    Default,

    /// <summary>Load the address: a <c>file:</c> address is read from disk wherever it is, <c>http:</c> and <c>https:</c> are fetched in the background.</summary>
    Allow,

    /// <summary>Refuse it: the element stays empty.</summary>
    Deny,

    /// <summary>The app supplies the document itself (<see cref="DocumentAnswer.Html"/>).</summary>
    Supply,
}

/// <summary>One document a page asks for.</summary>
/// <param name="Address">The absolute address: the element's <c>src</c> or <c>data</c> resolved against the address of the document that holds it.</param>
/// <param name="PageAddress">The address of the document that holds the element; null when it has none.</param>
public sealed record DocumentRequest(string Address, string? PageAddress);

/// <summary>The app's answer to a <see cref="DocumentRequest"/>.</summary>
/// <param name="Access">What to do.</param>
/// <param name="Html">The document, for <see cref="DocumentAccess.Supply"/>.</param>
public readonly record struct DocumentAnswer(DocumentAccess Access, string? Html = null)
{
    /// <summary>The built-in rule applies.</summary>
    public static DocumentAnswer Default => new(DocumentAccess.Default);

    /// <summary>Load the address, including a network address.</summary>
    public static DocumentAnswer Allow => new(DocumentAccess.Allow);

    /// <summary>Refuse the address.</summary>
    public static DocumentAnswer Deny => new(DocumentAccess.Deny);

    /// <summary>Show this document for the address.</summary>
    /// <param name="html">The document's source.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    public static DocumentAnswer Supply(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        return new(DocumentAccess.Supply, html);
    }
}
