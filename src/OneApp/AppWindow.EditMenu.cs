using OneRender.Interaction;
using OneApp.Rendering;
using OnePlatform;
using EventKind = OnePlatform.PlatformEventKind;

namespace OneApp;

// The window's edit menus: the context menu a right click or the Menu key opens, and the floating menu a long-pressed word brings up on a phone.
// Each is the system's own where the platform has one and a popup the app draws where it has not. They run the same commands as the keys.
public sealed partial class AppWindow
{
    private bool _touchMenuUp;
    private bool _touchMenuWired;
    private TouchMenuShown _touchMenuShown;
    private MenuHandle? _drawnMenu;

    /// <summary>What the system's floating menu was last told, so an unchanged selection does not tell it again.</summary>
    internal struct TouchMenuShown
    {
        private TextEditActions _actions;
        private ScreenRect _anchor;
        private bool _set;

        /// <summary>True when the menu has to be told: it was not told before, or the actions or the anchor differ. Remembers what it is given.</summary>
        internal bool Changed(TextEditActions actions, ScreenRect anchor)
        {
            if (_set && _actions == actions && _anchor.Equals(anchor))
            {
                return false;
            }

            (_actions, _anchor, _set) = (actions, anchor, true);
            return true;
        }
    }

    /// <summary>A menu row as the harness reports it.</summary>
    internal sealed record EditMenuRow(int Id, string Label, bool Enabled, string? Shortcut);

    /// <summary>An edit menu that is open: where it came from (<c>native</c>, <c>floating</c> or <c>drawn</c>), what it is for (<c>context</c> or <c>selection</c>) and its rows.</summary>
    internal sealed record EditMenuInfo(string Source, string Kind, IReadOnlyList<EditMenuRow> Rows);

    private void OpenContextMenu(in PlatformEvent e)
    {
        if (IsPopup || !_host.Options.DefaultContextMenu)
        {
            return;
        }

        float x, y;
        EditContext context;
        Misspelling? word = null;
        if (float.IsNaN(e.X) || float.IsNaN(e.Y))
        {
            if (!_screen.DispatchKeyboardContextMenu())
            {
                return;
            }

            (x, y) = _screen.KeyboardMenuPoint();
            context = _screen.EditContextNow();
            word = _screen.MisspellingAtCaret();
        }
        else
        {
            // The press already fired the page's contextmenu event; a listener that cancelled it has the menu.
            if (_screen.ContextMenuPrevented)
            {
                return;
            }

            (x, y) = (e.X, e.Y);
            context = _screen.PrepareContextMenu(x, y);
            var scale = _screen.Size.Scale;
            word = _screen.MisspellingAt(x / scale, y / scale);
            if (word is not null)
            {
                _screen.SelectMisspelling(word, x / scale, y / scale);
            }
        }

        if (context.Kind != EditKind.None)
        {
            OpenEditMenuFor(context, x, y, word);
        }
    }

    private void ShowEditContextMenu(EditContext context, float x, float y, SpellMenu? spell)
    {
        _spellMenu = spell;
        var layout = PageScreen.MenuLayout(context);
        if (layout.Count == 0)
        {
            return;
        }

        var available = _screen.AvailableEdit(context);
        if (Window.IsContextMenuSupported)
        {
            var native = new List<NativeMenuItem>();
            if (spell is not null)
            {
                for (var i = 0; i < spell.Suggestions.Count; i++)
                {
                    native.Add(new NativeMenuItem(SpellSuggestionId + i, spell.Suggestions[i]));
                }

                native.Add(new NativeMenuItem(SpellAddId, SpellLabel(SpellAddId)));
                native.Add(new NativeMenuItem(SpellIgnoreId, SpellLabel(SpellIgnoreId)));
                native.Add(NativeMenuItem.Separator);
            }

            foreach (var action in layout)
            {
                if (action == EditActions.None)
                {
                    native.Add(NativeMenuItem.Separator);
                    continue;
                }

                var (label, shortcut) = PageScreen.Describe(action);
                native.Add(new NativeMenuItem((int)action, label) { Enabled = (available & action) != 0, Accelerator = shortcut.Length == 0 ? null : shortcut });
            }

            if (TryNative(native, x, y))
            {
                return;
            }
        }

        var items = new List<MenuItem>();
        if (spell is not null)
        {
            for (var i = 0; i < spell.Suggestions.Count; i++)
            {
                var id = SpellSuggestionId + i;
                items.Add(new MenuItem(spell.Suggestions[i], () => RunSpell(id)));
            }

            items.Add(new MenuItem(SpellLabel(SpellAddId), () => RunSpell(SpellAddId)));
            items.Add(new MenuItem(SpellLabel(SpellIgnoreId), () => RunSpell(SpellIgnoreId)));
            items.Add(MenuItem.Separator());
        }

        foreach (var action in layout)
        {
            if (action == EditActions.None)
            {
                items.Add(MenuItem.Separator());
                continue;
            }

            var (label, shortcut) = PageScreen.Describe(action);
            var run = action;
            items.Add(new MenuItem(label, () => RunEdit(run)) { Enabled = (available & action) != 0, Shortcut = shortcut.Length == 0 ? null : shortcut });
        }

        ShowDrawn(new Menu(items), (int)x, (int)y);
    }

    private bool TryNative(List<NativeMenuItem> items, float x, float y)
    {
        try
        {
            var pending = Window.ShowContextMenuAsync(items, x, y);
            _ = AwaitNative(pending);
            return true;
        }
        catch (Exception ex) when (ex is ContextMenuUnavailableException or InvalidOperationException)
        {
            return false;
        }
    }

    private async Task AwaitNative(Task<ContextMenuResult> pending)
    {
        try
        {
            var result = await pending.ConfigureAwait(true);
            if (result.IsChosen && !IsClosed)
            {
                if (result.Id >= SpellSuggestionId)
                {
                    RunSpell(result.Id);
                }
                else
                {
                    RunEdit((EditActions)result.Id);
                }
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or OperationCanceledException)
        {
            // The window closed under the menu: nothing to run.
        }
    }

    private void ShowDrawn(Menu menu, int x, int y)
    {
        try
        {
            _drawnMenu = _host.ShowMenu(this, menu, x, y);
        }
        catch (PlatformException)
        {
            // The window system refused a popup here (it wants a recent click or key press in the window); the keys still work.
            _drawnMenu = null;
        }
    }

    // Runs a menu's command and shows its effect: the menu ran outside input handling, so the page is told to draw.
    private void RunEdit(EditActions action)
    {
        if (IsClosed)
        {
            return;
        }

        _screen.PerformEdit(action);
        if (_touchMenuUp)
        {
            // Copy, Cut and Paste end a touch selection as they do on a phone; Select All keeps it, with the menu back.
            if (action != EditActions.SelectAll)
            {
                _screen.EndTouchSelection(collapse: true);
            }
            else
            {
                _screen.TouchLongPressEnded();
            }

            _touchMenuUp = false;
        }

        DrawPending = true;
        _host.NoteAccessibilityChange();
    }

    // ---- the floating menu of a touch selection --------------------------------------------------------------------------------------

    /// <summary>Shows, moves or hides the touch selection's menu to match what the page says it should be. Cheap when nothing changed.</summary>
    internal void SyncTouchMenu()
    {
        if (IsPopup)
        {
            return;
        }

        var state = _screen.TouchMenu;
        if (state is null)
        {
            if (_touchMenuUp)
            {
                _touchMenuUp = false;
                _touchMenuShown = default;
                if (Window.IsTextEditMenuSupported)
                {
                    Window.HideTextEditMenu();
                }
                else
                {
                    _drawnMenu?.Close();
                    _drawnMenu = null;
                }
            }

            return;
        }

        var anchor = state.Value.Anchor;
        var actions = state.Value.Actions;
        if (Window.IsTextEditMenuSupported)
        {
            if (!_touchMenuWired)
            {
                _touchMenuWired = true;
                Window.TextEditMenuChosen += choice =>
                {
                    _touchMenuUp = true;
                    _touchMenuShown = default;
                    switch (choice.Action)
                    {
                        case TextEditAction.Cut:
                            RunEdit(EditActions.Cut);
                            break;
                        case TextEditAction.Copy:
                            RunEdit(EditActions.Copy);
                            break;
                        case TextEditAction.Paste:
                            RunEdit(EditActions.Paste);
                            break;
                        case TextEditAction.SelectAll:
                            RunEdit(EditActions.SelectAll);
                            break;
                        case TextEditAction.Share:
                            ShareSelection();
                            break;
                    }
                };
                Window.TextEditMenuDismissed += () =>
                {
                    _touchMenuUp = false;
                    _touchMenuShown = default;
                };
            }

            var standard = StandardMenuActions(actions, state.Value.CanShare);
            if (standard == TextEditActions.None)
            {
                // A menu with nothing to offer is not shown (the system's menu refuses to build one); one already up for other items goes away.
                if (_touchMenuUp)
                {
                    _touchMenuUp = false;
                    _touchMenuShown = default;
                    Window.HideTextEditMenu();
                }

                return;
            }

            var rect = new ScreenRect((int)anchor.X, (int)anchor.Y, (int)Math.Ceiling(anchor.Width), (int)Math.Ceiling(anchor.Height));
            // The system's menu is told only what changed: a menu the user has just picked from is already closing on its own, and telling
            // it again before the pick has reached us would open a second one.
            if (_touchMenuUp && !_touchMenuShown.Changed(standard, rect))
            {
                return;
            }

            try
            {
                Window.ShowTextEditMenu(new TextEditMenu(standard), rect);
                _touchMenuUp = true;
            }
            catch (TextEditMenuUnavailableException)
            {
                _touchMenuUp = false;
            }

            return;
        }

        // No floating menu on this system (a touch screen on a desktop, a headless run): the same commands in a popup under the selection.
        if (_touchMenuUp && _drawnMenu is { IsOpen: true })
        {
            return;
        }

        var items = new List<MenuItem>();
        foreach (var action in new[] { EditActions.Cut, EditActions.Copy, EditActions.Paste, EditActions.SelectAll })
        {
            if ((actions & action) == 0)
            {
                continue;
            }

            var (label, _) = PageScreen.Describe(action);
            var run = action;
            items.Add(new MenuItem(label, () =>
            {
                _touchMenuUp = true;
                RunEdit(run);
            }));
        }

        if (items.Count == 0)
        {
            return;
        }

        _touchMenuUp = true;
        ShowDrawn(new Menu(items), (int)anchor.X, (int)(anchor.Y + anchor.Height));
        if (_drawnMenu is null)
        {
            _touchMenuUp = false;
        }
    }

    /// <summary>The rows the system's floating menu is asked for: the page's actions, with Share beside Copy. None when there is nothing to offer, and then no menu is shown.</summary>
    internal static TextEditActions StandardMenuActions(EditActions actions, bool canShare)
    {
        var standard = TextEditActions.None;
        standard |= (actions & EditActions.Cut) != 0 ? TextEditActions.Cut : 0;
        standard |= (actions & EditActions.Copy) != 0 ? TextEditActions.Copy | (canShare ? TextEditActions.Share : 0) : 0;
        standard |= (actions & EditActions.Paste) != 0 ? TextEditActions.Paste : 0;
        standard |= (actions & EditActions.SelectAll) != 0 ? TextEditActions.SelectAll : 0;
        return standard;
    }

    private void ShareSelection()
    {
        var text = _screen.EditSelectedText(_screen.EditContextNow());
        if (text.Length > 0)
        {
            try
            {
                _host.Platform.Share(new ShareRequest(text));
            }
            catch (MobileCapabilityException)
            {
                // No share sheet on this system.
            }
        }
    }

    // ---- what the harness sees -----------------------------------------------------------------------------------------------------

    /// <summary>The edit menu that is open now, native, floating or drawn; null when none.</summary>
    internal EditMenuInfo? OpenEditMenu()
    {
        var hooks = Window.TestHooks;
        if (hooks.OpenContextMenu is { } native)
        {
            var rows = new List<EditMenuRow>();
            foreach (var item in native)
            {
                if (!item.IsSeparator)
                {
                    rows.Add(new EditMenuRow(item.Id, item.Label, item.Enabled, item.Accelerator));
                }
            }

            return new EditMenuInfo("native", "context", rows);
        }

        if (hooks.OpenTextEditMenu is { } floating)
        {
            var rows = new List<EditMenuRow>();
            void Add(TextEditActions flag, EditActions action)
            {
                if ((floating.Standard & flag) != 0)
                {
                    rows.Add(new EditMenuRow((int)action, PageScreen.Describe(action).Label, true, null));
                }
            }

            Add(TextEditActions.Cut, EditActions.Cut);
            Add(TextEditActions.Copy, EditActions.Copy);
            Add(TextEditActions.Paste, EditActions.Paste);
            Add(TextEditActions.SelectAll, EditActions.SelectAll);
            if ((floating.Standard & TextEditActions.Share) != 0)
            {
                rows.Add(new EditMenuRow(1000, "Share", true, null));
            }

            return new EditMenuInfo("floating", "selection", rows);
        }

        if (_host.OpenMenuPopup is { } popup && popup.Window.Parent == this)
        {
            var rows = new List<EditMenuRow>();
            var index = 0;
            foreach (var item in popup.Menu.Items)
            {
                if (!item.IsSeparator)
                {
                    rows.Add(new EditMenuRow(index, item.Label, item.Enabled, item.Shortcut));
                }

                index++;
            }

            return new EditMenuInfo("drawn", _touchMenuUp ? "selection" : "context", rows);
        }

        return null;
    }

    /// <summary>Picks a row of the open edit menu by its id, as a click or a tap on it does. False when no menu is open or the row is absent or disabled.</summary>
    internal bool ChooseEditMenuRow(EditMenuInfo menu, EditMenuRow row)
    {
        if (!row.Enabled)
        {
            return false;
        }

        var hooks = Window.TestHooks;
        switch (menu.Source)
        {
            case "native":
                return hooks.ChooseContextMenuItem(row.Id);
            case "floating":
                var action = (EditActions)row.Id;
                var choice = row.Id == 1000 ? TextEditAction.Share : action switch
                {
                    EditActions.Cut => TextEditAction.Cut,
                    EditActions.Copy => TextEditAction.Copy,
                    EditActions.Paste => TextEditAction.Paste,
                    _ => TextEditAction.SelectAll,
                };
                return hooks.ChooseTextEditAction(new TextEditChoice(choice));
            default:
                return _host.OpenMenuPopup?.PickItem(row.Id) == true;
        }
    }
}
