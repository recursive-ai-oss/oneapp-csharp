using OneApp.Editing;
using OneUI.Components;

namespace Jotter;

/// <summary>
/// A small notebook: a title and a list of lines, with undo and redo for every edit, and a Save that writes to an OneLite database.
/// Typing into one field is one undo step; "Add three" is one step made of three edits; Save marks the document clean.
/// </summary>
public partial class JotterPage
{
    private readonly Func<Task<JotStore>>? _open;
    private JotStore? _store;
    private int _nextId = 1;

    /// <summary>The undo history of the page's document. The native window is given this same object, so its keys and Edit menu act on it.</summary>
    public UndoHistory History { get; }

    /// <summary>Set by a host that applies undo keys itself (the native window does); the browser build leaves it false and the page reads the keys.</summary>
    public bool HostHandlesUndoKeys { get; init; }

    /// <summary>Set by a host that has a place for an Edit menu; the page shows an Edit button that calls it.</summary>
    public Action? ShowEditMenu { get; init; }

    [State]
    public partial string Title { get; set; }

    // What the title field shows; it follows the typing, while Title is the committed text the history works on.
    [State]
    public partial string TitleField { get; set; }

    [State]
    public partial string Draft { get; set; }

    [State]
    public partial List<JotItem> Items { get; set; }

    [State]
    public partial string UndoText { get; set; }

    [State]
    public partial string RedoText { get; set; }

    [State]
    public partial bool CanUndo { get; set; }

    [State]
    public partial bool CanRedo { get; set; }

    [State]
    public partial bool Dirty { get; set; }

    [State]
    public partial string Status { get; set; }

    /// <summary>Starts a page. With no <paramref name="open"/> the page is only in memory and Save is hidden.</summary>
    /// <param name="open">Opens the saved document's store; runs once, when the page is mounted.</param>
    /// <param name="history">The history to record on; a new one when null.</param>
    public JotterPage(Func<Task<JotStore>>? open = null, UndoHistory? history = null)
    {
        _open = open;
        History = history ?? new UndoHistory();
        Title = "";
        TitleField = "";
        Draft = "";
        Items = [];
        UndoText = "Undo";
        RedoText = "Redo";
        Status = open is null ? "" : "Loading...";
        History.Changed += SyncHistory;
        SyncHistory();
    }

    /// <summary>Whether the page has a database to save to.</summary>
    public bool CanSave => _open is not null;

    /// <summary>The current document as it would be saved, for the harness and tests.</summary>
    public string Summary => Title + "|" + string.Join(",", Items.Select(i => i.Text));

    protected override void OnMounted()
    {
        if (_open is not null)
        {
            _ = LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            _store = await _open!();
            var (title, items) = await _store.LoadAsync();
            SetTitle(title);
            Items = items;
            _nextId = items.Count == 0 ? 1 : items.Max(i => i.Id) + 1;
            History.Clear();
            Status = items.Count == 0 && title.Length == 0 ? "New notebook" : "Loaded " + items.Count + " lines";
        }
        catch (Exception e)
        {
            Status = "Could not open the database: " + e.Message;
        }
    }

    private void SyncHistory()
    {
        CanUndo = History.CanUndo;
        CanRedo = History.CanRedo;
        UndoText = History.CanUndo && History.UndoLabel.Length > 0 ? "Undo " + History.UndoLabel : "Undo";
        RedoText = History.CanRedo && History.RedoLabel.Length > 0 ? "Redo " + History.RedoLabel : "Redo";
        Dirty = !History.IsClean;
    }

    private void Save() => _ = SaveCore();

    private async Task SaveCore()
    {
        if (_store is null)
        {
            return;
        }

        // The state being saved is what the history marks clean, even if the person keeps typing while the write runs.
        var title = Title;
        var items = Items;
        var version = History.UndoCount;
        try
        {
            await _store.SaveAsync(title, items);
            if (History.UndoCount == version)
            {
                History.MarkClean();
            }

            Status = "Saved " + items.Count + " lines";
        }
        catch (Exception e)
        {
            Status = "Save failed: " + e.Message;
        }
    }

    // A field's own history undoes its typing while it has focus; the page records one step when the edit is committed (Enter or leaving the field),
    // so the step is the whole edit and the Edit menu can undo it after the field has lost focus.
    private void TitleChanged(InputEvent e)
    {
        if (e.Value == Title)
        {
            return;
        }

        var before = Title;
        SetTitle(e.Value);
        History.Record(new ValueEdit<string>("title", before, e.Value, SetTitle));
    }

    private void SetTitle(string value)
    {
        Title = value;
        TitleField = value;
    }

    private void DraftKey(KeyboardEvent e)
    {
        if (UndoChord(e) != UndoShortcut.None)
        {
            // The field's own history is the browser's to run.
            e.StopPropagation();
        }
        else if (e.Key == "Enter")
        {
            Add();
        }
    }

    private static void FieldKey(KeyboardEvent e)
    {
        if (UndoChord(e) != UndoShortcut.None)
        {
            e.StopPropagation();
        }
    }

    private void Add()
    {
        var text = Draft.Trim();
        if (text.Length == 0)
        {
            return;
        }

        AddItem(text);
        Draft = "";
    }

    private void AddThree()
    {
        // One step for the person, three edits underneath.
        using var group = History.BeginGroup("three lines");
        AddItem("First");
        AddItem("Second");
        AddItem("Third");
    }

    private void AddItem(string text)
    {
        var item = new JotItem(_nextId++, text);
        History.Do("add line", () => Items = [.. Items, item], () => Items = [.. Items.Where(i => i.Id != item.Id)]);
    }

    private void Remove(int id)
    {
        var index = Items.FindIndex(i => i.Id == id);
        if (index < 0)
        {
            return;
        }

        var item = Items[index];
        History.Do("delete line", () => Items = [.. Items.Where(i => i.Id != id)], () =>
        {
            var at = Math.Min(index, Items.Count);
            Items = [.. Items.Take(at), item, .. Items.Skip(at)];
        });
    }

    private void Rename(int id, string text)
    {
        var current = Items.Find(i => i.Id == id);
        if (current is null || current.Text == text)
        {
            return;
        }

        void Apply(string value) => Items = [.. Items.Select(i => i.Id == id ? i with { Text = value } : i)];
        Apply(text);
        History.Record(new ValueEdit<string>("edit line", current.Text, text, Apply));
    }

    private void UndoClicked() => History.Undo();

    private void RedoClicked() => History.Redo();

    private void EditClicked() => ShowEditMenu?.Invoke();

    private static UndoShortcut UndoChord(KeyboardEvent e) =>
        UndoShortcuts.Match(e.Key, e.CtrlKey, e.MetaKey, e.ShiftKey, e.AltKey, mac: e.MetaKey && !e.CtrlKey);

    private void WindowKey(KeyboardEvent e)
    {
        if (HostHandlesUndoKeys)
        {
            return;
        }

        var chord = UndoChord(e);
        if (chord == UndoShortcut.None)
        {
            return;
        }

        e.PreventDefault();
        if (chord == UndoShortcut.Redo)
        {
            History.Redo();
        }
        else
        {
            History.Undo();
        }
    }
}
