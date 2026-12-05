using System.Reflection;
using OneRender.Interaction;
using OneRender.Tree;

/// <summary>The Hello page's behaviour: the counter button and the echo line. Kept apart from Program so tests can run the same page.</summary>
internal sealed class HelloApp
{
    private int _count;

    /// <summary>The page's HTML, embedded in the assembly that compiled this file.</summary>
    public static string LoadHtml()
    {
        using var stream = typeof(HelloApp).Assembly.GetManifestResourceStream("Page.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Runs every time the page is made (the page is made again when the window is resized), so the count survives.</summary>
    public void Wire(InteractivePage page)
    {
        // An edit lays the page out again, and a node found before it belongs to the earlier layout: look the element up each time.
        page.SetTextContent(page.FindElement("counter"), $"Clicked {_count} times");
        page.Events.AddEventListener(EventTarget.Of(page.FindElement("count")), "click", _ =>
        {
            _count++;
            page.SetTextContent(page.FindElement("counter"), $"Clicked {_count} times");
        });
        page.Events.AddEventListener(EventTarget.Of(page.FindElement("name")), "input", _ =>
            page.SetTextContent(page.FindElement("echo"), "Hello, " + page.GetValue(page.FindElement("name")) + "!"));
    }
}
