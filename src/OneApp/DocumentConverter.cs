namespace OneApp;

/// <summary>
/// Turns a document that is not HTML, such as a PDF, into HTML a frame can show, so <c>iframe</c>, <c>object</c> and <c>embed</c> elements can hold it
/// (see <see cref="AppOptions.DocumentConverters"/>). The converter sees the bytes of every document the app's rule lets through, after the rule
/// (<see cref="AppOptions.Documents"/>) allowed the address; it answers null for a kind it does not know, and the next converter is tried.
/// </summary>
public interface IDocumentConverter
{
    /// <summary>The largest document, in bytes, this converter wants to see. Larger ones are not read. Called once per window.</summary>
    long MaxBytes { get; }

    /// <summary>
    /// Makes the HTML that shows <paramref name="content"/>, or returns null when the converter does not handle this kind of document or cannot read it.
    /// The HTML may name pictures as <c>data:</c> addresses and may use ids for <c>#fragment</c> addresses to scroll to. Called on the UI thread for a file and on a
    /// thread-pool thread for a document fetched from the network, so it must not touch windows or pages; it must be safe to run concurrently. A converter
    /// that throws is treated as returning null.
    /// </summary>
    /// <param name="content">The document's bytes.</param>
    /// <param name="address">The absolute address it came from.</param>
    /// <returns>The HTML document, or null.</returns>
    string? ToHtml(ReadOnlyMemory<byte> content, string address);
}
