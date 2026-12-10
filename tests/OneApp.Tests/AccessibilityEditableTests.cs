using OnePlatform;
using OnePlatform.DBus;

namespace OneApp.Tests;

// Text and EditableText of a contenteditable element over the AT-SPI bridge, read and driven the way a screen reader does.
public sealed partial class AccessibilityBridgeTests
{
    private const string EditablePage = """
        <html><head><title>Editable</title></head><body style="margin:0;font-size:14px">
        <div id="ed" contenteditable="true" aria-label="Notes" style="width:300px;height:100px"><p>Hello <b>big</b> world</p><p>Second</p></div>
        <button id="go" style="width:100px;height:30px">Go</button>
        </body></html>
        """;

    private (string, string) FindEditable((string, string) from)
    {
        foreach (var c in Children(from))
        {
            if (Call(c, "org.a11y.atspi.Accessible", "GetInterfaces").Body[0].GetStrings().Contains("org.a11y.atspi.EditableText"))
            {
                return c;
            }

            try
            {
                return FindEditable(c);
            }
            catch (InvalidOperationException)
            {
            }
        }

        throw new InvalidOperationException("No editable object.");
    }

    private string TextOfAll((string, string) o) =>
        Call(o, "org.a11y.atspi.Text", "GetText", DBusValue.FromInt32(0), DBusValue.FromInt32(-1)).Body[0].GetString();

    private (string, string) FocusedEditable(AppHost host, out string page)
    {
        host.Step(0);
        Listen();
        var app = Connected();
        var ed = FindEditable(Children(app)[0]);
        host.Platform.Injector.KeyPress(host.MainWindow.Window.Id, Key.Tab);
        PumpUntil(() => SawEvent("StateChanged", "focused", 1, ed.Item2), "the editable element did not take focus");
        page = "";
        return ed;
    }

    [Fact]
    public void AContentEditableElementExportsItsTextAndRuns()
    {
        var host = Start(html: EditablePage);
        host.Step(0);
        var app = Connected();
        var ed = FindEditable(Children(app)[0]);
        Assert.Contains("org.a11y.atspi.Text", Call(ed, "org.a11y.atspi.Accessible", "GetInterfaces").Body[0].GetStrings());
        Assert.True(Has(StatesOf(ed), 7), "editable");   // ATSPI_STATE_EDITABLE
        Assert.True(Has(StatesOf(ed), 17), "multi line"); // ATSPI_STATE_MULTI_LINE
        Assert.Equal("Hello big world\nSecond", TextOfAll(ed));
        Assert.Equal(22, Prop(ed, "org.a11y.atspi.Text", "CharacterCount").GetInt32());
        Assert.Equal(("Second", 16, 22), TextAt(ed, 18, 3));
        Assert.Equal(("big ", 6, 10), TextAt(ed, 7, 1));

        var plain = Call(ed, "org.a11y.atspi.Text", "GetAttributeRun", DBusValue.FromInt32(2), DBusValue.FromBoolean(false)).Body;
        var bold = Call(ed, "org.a11y.atspi.Text", "GetAttributeRun", DBusValue.FromInt32(7), DBusValue.FromBoolean(false)).Body;
        Assert.Equal("400", plain[0].Items.First(e => e.Items[0].GetString() == "weight").Items[1].GetString());
        Assert.Equal("700", bold[0].Items.First(e => e.Items[0].GetString() == "weight").Items[1].GetString());
        Assert.Equal((6, 9), (bold[1].GetInt32(), bold[2].GetInt32()));
    }

    [Fact]
    public void CaretAndSelectionReadAndWriteTheDocumentSelection()
    {
        var host = Start(html: EditablePage);
        var ed = FocusedEditable(host, out _);
        Assert.True(Call(ed, "org.a11y.atspi.Text", "SetSelection", DBusValue.FromInt32(0), DBusValue.FromInt32(6), DBusValue.FromInt32(9)).Body[0].GetBoolean());
        Assert.Equal(9, Prop(ed, "org.a11y.atspi.Text", "CaretOffset").GetInt32());
        Assert.Equal(1, Call(ed, "org.a11y.atspi.Text", "GetNSelections").Body[0].GetInt32());
        var sel = Call(ed, "org.a11y.atspi.Text", "GetSelection", DBusValue.FromInt32(0)).Body[0].Items;
        Assert.Equal((6, 9), (sel[0].GetInt32(), sel[1].GetInt32()));
        PumpUntil(() => SawEvent("TextSelectionChanged", ""), "no selection event");

        var page = host.MainWindow.Page!;
        var s = page.DocumentSelection;
        Assert.Equal("big", s.AnchorNode.Data.ToString()[s.AnchorOffset..]);

        Assert.True(Call(ed, "org.a11y.atspi.Text", "SetCaretOffset", DBusValue.FromInt32(18)).Body[0].GetBoolean());
        Assert.Equal(18, Prop(ed, "org.a11y.atspi.Text", "CaretOffset").GetInt32());
        PumpUntil(() => SawEvent("TextCaretMoved", "", 18), "no caret event");
        Assert.Equal(0, Call(ed, "org.a11y.atspi.Text", "GetNSelections").Body[0].GetInt32());
    }

    [Fact]
    public void EditableTextEditsTheDocumentAndAnnouncesInsertBeforeCaret()
    {
        var host = Start(html: EditablePage);
        var ed = FocusedEditable(host, out _);
        var page = host.MainWindow.Page!;
        Assert.True(Call(ed, "org.a11y.atspi.EditableText", "InsertText", DBusValue.FromInt32(5), DBusValue.FromString(","), DBusValue.FromInt32(1)).Body[0].GetBoolean());
        Assert.Equal("Hello, big world\nSecond", TextOfAll(ed));
        Assert.Contains("Hello, big world", page.GetTextContent(page.FindElement("ed")));
        PumpUntil(() => SawEvent("TextCaretMoved", "", 6), "no caret event after the insert");
        var order = _events.ToArray().Where(m => m.Path == ed.Item2).Select(m => m.Member + ":" + m.Body[0].GetString()).ToList();
        Assert.True(order.LastIndexOf("TextChanged:insert") < order.LastIndexOf("TextCaretMoved:"), "text-changed comes before text-caret-moved: " + string.Join(" ", order));
        var ins = _events.ToArray().Last(m => m.Path == ed.Item2 && m.Member == "TextChanged" && m.Body[0].GetString() == "insert");
        Assert.Equal((5, 1, ","), (ins.Body[1].GetInt32(), ins.Body[2].GetInt32(), ins.Body[3].GetVariant().GetString()));

        Assert.True(Call(ed, "org.a11y.atspi.EditableText", "DeleteText", DBusValue.FromInt32(0), DBusValue.FromInt32(7)).Body[0].GetBoolean());
        Assert.Equal("big world\nSecond", TextOfAll(ed));
        PumpUntil(() => SawEvent("TextChanged", "delete", 0), "no delete event");

        Assert.True(Call(ed, "org.a11y.atspi.EditableText", "SetTextContents", DBusValue.FromString("Fresh")).Body[0].GetBoolean());
        Assert.Equal("Fresh", TextOfAll(ed));
        Assert.Equal(5, Prop(ed, "org.a11y.atspi.Text", "CaretOffset").GetInt32());
    }

    [Fact]
    public void TypingInAnEditingHostIsAnnounced()
    {
        var host = Start(html: EditablePage);
        var ed = FocusedEditable(host, out _);
        Assert.True(Call(ed, "org.a11y.atspi.Text", "SetCaretOffset", DBusValue.FromInt32(5)).Body[0].GetBoolean());
        host.Platform.Injector.Text(host.MainWindow.Window.Id, "!");
        PumpUntil(() => SawEvent("TextChanged", "insert", 5), "typing was not announced");
        Assert.Equal("Hello! big world\nSecond", TextOfAll(ed));
        PumpUntil(() => SawEvent("TextCaretMoved", "", 6), "no caret event after typing");
    }

    [Fact]
    public void CopyCutAndPasteGoThroughTheClipboard()
    {
        var host = Start(html: EditablePage);
        var ed = FocusedEditable(host, out _);
        Assert.True(Call(ed, "org.a11y.atspi.EditableText", "CopyText", DBusValue.FromInt32(6), DBusValue.FromInt32(9)).Body[0].GetBoolean());
        Assert.True(Call(ed, "org.a11y.atspi.EditableText", "CutText", DBusValue.FromInt32(5), DBusValue.FromInt32(9)).Body[0].GetBoolean());
        Assert.Equal("Hello world\nSecond", TextOfAll(ed));
        Assert.True(Call(ed, "org.a11y.atspi.EditableText", "PasteText", DBusValue.FromInt32(0)).Body[0].GetBoolean());
        // A space typed at the edge of a text becomes a no-break space, as it does in a browser's editor.
        Assert.Equal(" bigHello world\nSecond", TextOfAll(ed).Replace('\u00a0', ' '));
        Assert.False(Call(ed, "org.a11y.atspi.EditableText", "PasteText", DBusValue.FromInt32(99)).Body[0].GetBoolean());
    }
}
