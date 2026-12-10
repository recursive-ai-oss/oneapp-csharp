using System.Net;
using OnePlatform;
using OneApp.Rendering;
using EventKind = OnePlatform.PlatformEventKind;

namespace OneApp;

// Find in page, as a browser's: Ctrl+F (Command+F on macOS) opens a bar in the window's top right corner, typing searches, Enter and Shift+Enter move
// between matches, Escape closes it and clears the highlights. The engine searches and highlights (InteractivePage.FindText); this file owns the bar
// and the keys. The bar is a small page of its own drawn over the window's page, so it is never part of the app's document, its tree or its layout.
public sealed partial class AppWindow
{
    // CSS pixels. The bar does not follow the page zoom: it is the window's, as a browser's find bar is.
    private const int FindBarWidth = 360;
    private const int FindBarHeight = 40;
    private const int FindBarTop = 12;
    private const int FindBarRight = 16;
    private const int FindButton = 28;
    private const int FindGap = 4;
    private const int FindPad = 7; // the bar's 1px border plus its 6px padding

    private bool _findOpen;
    private bool _findShortcut = true;
    private string _findQuery = "";
    private int _findCount;
    private int _findActive = -1;
    private PageScreen? _findBar;
    private bool _findBarDark;

    // What has keyboard focus in the bar: the text field, or one of its buttons. Tab and Shift+Tab walk them and wrap, as a browser's find bar does.
    private const int FindFieldFocus = 0;
    private const int FindPrevFocus = 1;
    private const int FindNextFocus = 2;
    private const int FindCloseFocus = 3;
    private const int FindFocusCount = 4;
    private int _findFocus;

    // The input method's text that is not committed yet, shown in the field underlined.
    private string _findPreedit = "";

    /// <summary>
    /// Whether Ctrl and F (Command and F on macOS) open the find bar, unless the page cancels the key. Default true; <see cref="AppOptions.FindShortcut"/> sets it for
    /// new windows. <see cref="OpenFind"/> opens the bar either way.
    /// </summary>
    public bool FindShortcut
    {
        get => _findShortcut;
        set => _findShortcut = value;
    }

    /// <summary>Whether the find bar is open.</summary>
    public bool IsFindOpen => _findOpen;

    /// <summary>The text the find bar searches for; empty when the bar is closed.</summary>
    public string FindQuery => _findOpen ? _findQuery : "";

    /// <summary>How many matches the find bar's search has in the page (at most 10,000); 0 when the bar is closed or nothing matched.</summary>
    public int FindCount => _findOpen ? _findCount : 0;

    /// <summary>The 0-based index of the active match, the orange one, or -1 when there is none.</summary>
    public int FindActiveIndex => _findOpen ? _findActive : -1;

    /// <summary>
    /// Opens the find bar, or, when it is open, leaves it open, and searches for <paramref name="query"/> when one is given. The first match at or below the top of
    /// the window becomes the active one and is scrolled into view. Call on the UI thread.
    /// </summary>
    /// <param name="query">The text to find; null keeps what the bar already holds.</param>
    /// <exception cref="InvalidOperationException">The window is closed.</exception>
    public void OpenFind(string? query = null)
    {
        if (IsClosed)
        {
            throw new InvalidOperationException("The window is closed.");
        }

        _findOpen = true;
        _findFocus = FindFieldFocus;
        if (query is not null)
        {
            _findQuery = query;
        }

        RunFind();
    }

    /// <summary>Replaces the find bar's text and searches again; opens the bar if it is closed. Call on the UI thread.</summary>
    /// <param name="query">The text to find. Empty clears the highlights and keeps the bar open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is null.</exception>
    public void SetFindQuery(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        OpenFind(query);
    }

    /// <summary>Makes the next or the previous match the active one, wrapping around, and scrolls it into view. Call on the UI thread.</summary>
    /// <param name="forward">True for the next match in the page.</param>
    /// <returns>False when the bar is closed or nothing matched.</returns>
    public bool FindNext(bool forward = true)
    {
        if (!_findOpen || _screen.Interactive is null)
        {
            return false;
        }

        var moved = _screen.FindNext(forward);
        _findActive = _screen.FindActiveIndex;
        AfterFindChange();
        return moved;
    }

    /// <summary>Closes the find bar and removes the highlights. The page's selection stays, so the match that was active can be copied. Does nothing when it is closed.</summary>
    public void CloseFind()
    {
        if (!_findOpen)
        {
            return;
        }

        _findOpen = false;
        _findPreedit = "";
        _findQuery = "";
        _findCount = 0;
        _findActive = -1;
        _findBar = null;
        _screen.ClearFind();
        _screen.Bar = null;
        AfterFindChange();
    }

    private bool TryFindKey(in PlatformEvent e, string domKey)
    {
        if (!_findShortcut || e.Kind != EventKind.KeyDown || (e.Modifiers & KeyModifiers.Shift) != 0 || !IsCommandChord(e.Modifiers)
            || !string.Equals(domKey, "f", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        OpenFind();
        return true;
    }

    // Searches for the bar's text and shows the result. A new query starts from the top of the window again.
    private void RunFind()
    {
        if (_screen.Interactive is not null)
        {
            EnsurePage();
            _findCount = _findQuery.Length == 0 ? 0 : _screen.Find(_findQuery);
            _findActive = _findCount == 0 ? -1 : _screen.FindActiveIndex;
        }
        else
        {
            _findCount = 0;
            _findActive = -1;
        }

        AfterFindChange();
    }

    private void AfterFindChange()
    {
        if (_findOpen)
        {
            BuildFindBar();
        }

        DrawPending = true;
        _host.NoteAccessibilityChange();
        SyncTextInput();
    }

    // The keys and the pointer the open bar takes before the page sees them. Returns true when the event was the bar's.
    private bool FindInput(in PlatformEvent e)
    {
        switch (e.Kind)
        {
            case EventKind.KeyDown or EventKind.KeyUp:
                {
                    var down = e.Kind == EventKind.KeyDown;
                    var chord = (e.Modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0;
                    var shift = (e.Modifiers & KeyModifiers.Shift) != 0;
                    if (chord)
                    {
                        if (IsCommandChord(e.Modifiers) && e.Key == Key.F)
                        {
                            // The chord again keeps the bar open, as in a browser.
                            return true;
                        }

                        if (IsCommandChord(e.Modifiers) && e.Key == Key.G)
                        {
                            if (down)
                            {
                                FindNext(!shift);
                            }

                            return true;
                        }

                        // Zoom, print and the like still work with the bar open.
                        return false;
                    }

                    if (!down || _findPreedit.Length > 0)
                    {
                        // Keys pressed while the input method holds a preedit are the input method's: Escape cancels the preedit instead of closing the bar,
                        // and Enter that commits does not also jump to the next match.
                        return true;
                    }

                    switch (e.Key)
                    {
                        case Key.Escape:
                            CloseFind();
                            break;
                        case Key.Tab:
                            FindMoveFocus(shift ? -1 : 1);
                            break;
                        case Key.Enter or Key.KeypadEnter or Key.Space when _findFocus != FindFieldFocus:
                            FindPressFocused();
                            break;
                        case Key.Enter or Key.KeypadEnter or Key.F3:
                            FindNext(!shift);
                            break;
                        case Key.Backspace when _findFocus == FindFieldFocus && _findPreedit.Length == 0:
                            if (_findQuery.Length > 0)
                            {
                                var cut = _findQuery.Length > 1 && char.IsLowSurrogate(_findQuery[^1]) && char.IsHighSurrogate(_findQuery[^2]) ? 2 : 1;
                                _findQuery = _findQuery[..^cut];
                                RunFind();
                            }

                            break;
                        default:
                            // The rest belongs to the bar's text field: its text comes as a text event, and the page must not scroll or act on it.
                            break;
                    }

                    return true;
                }

            case EventKind.TextInput when !string.IsNullOrEmpty(e.Text):
                {
                    if (_findFocus != FindFieldFocus)
                    {
                        return true;
                    }

                    // The committed text replaces the preedit it came from.
                    _findPreedit = "";
                    var added = false;
                    foreach (var c in e.Text)
                    {
                        if (c >= ' ' && c != '\u007f')
                        {
                            _findQuery += c;
                            added = true;
                        }
                    }

                    if (added)
                    {
                        RunFind();
                    }
                    else
                    {
                        AfterFindChange();
                    }

                    return true;
                }

            case EventKind.TextComposition:
                // An input method's uncommitted text shows in the field, underlined, until it commits or cancels; it is not searched for yet.
                if (_findFocus == FindFieldFocus)
                {
                    var preedit = e.Text ?? "";
                    if (!string.Equals(preedit, _findPreedit, StringComparison.Ordinal))
                    {
                        _findPreedit = preedit;
                        AfterFindChange();
                    }
                }

                return true;
            case EventKind.PointerButtonDown or EventKind.PointerButtonUp when InFindBar(e.X, e.Y):
                if (e.Kind == EventKind.PointerButtonDown && e.Button == MouseButton.Left)
                {
                    PressFindBar(e.X, e.Y);
                }

                return true;
            default:
                return false;
        }
    }

    // Device pixels of the bar's box.
    private (float L, float T, float R, float B) FindBarBox()
    {
        var s = Window.Scale > 0 ? Window.Scale : 1f;
        var right = Window.Width - (FindBarRight * s);
        return (right - (FindBarWidth * s), FindBarTop * s, right, (FindBarTop + FindBarHeight) * s);
    }

    private bool InFindBar(float x, float y)
    {
        var (l, t, r, b) = FindBarBox();
        return x >= l && x < r && y >= t && y < b;
    }

    // The previous, next and close buttons, right to left from the bar's padding.
    private void PressFindBar(float x, float y)
    {
        _ = y;
        var s = Window.Scale > 0 ? Window.Scale : 1f;
        var inner = FindBarBox().R - (FindPad * s);
        var fromRight = (inner - x) / s;
        if (fromRight < 0)
        {
            return;
        }

        if (fromRight < FindButton)
        {
            CloseFind();
        }
        else if (fromRight >= FindButton + FindGap && fromRight < (2 * FindButton) + FindGap)
        {
            FindNext(forward: true);
        }
        else if (fromRight >= (2 * (FindButton + FindGap)) && fromRight < (3 * FindButton) + (2 * FindGap))
        {
            FindNext(forward: false);
        }
        else if (fromRight >= (3 * (FindButton + FindGap)) && _findFocus != FindFieldFocus)
        {
            // A click in the field puts the keyboard back in it.
            _findFocus = FindFieldFocus;
            AfterFindChange();
        }
    }

    private void FindMoveFocus(int step)
    {
        _findFocus = (_findFocus + step + FindFocusCount) % FindFocusCount;
        if (_findFocus != FindFieldFocus && _findPreedit.Length > 0)
        {
            _findPreedit = "";
        }

        AfterFindChange();
    }

    // Enter or Space on a focused button: what a click on it does.
    private void FindPressFocused() => FindPress(_findFocus);

    private bool FindPress(int part)
    {
        switch (part)
        {
            case FindPrevFocus:
                FindNext(forward: false);
                return true;
            case FindNextFocus:
                FindNext(forward: true);
                return true;
            case FindCloseFocus:
                CloseFind();
                return true;
            default:
                return false;
        }
    }

    // Where input methods put their popup: the bar's text, in device pixels.
    private (int X, int Y, int W, int H)? FindInputArea()
    {
        if (_findFocus != FindFieldFocus)
        {
            return null;
        }

        var (l, t, _, b) = FindBarBox();
        var s = Window.Scale > 0 ? Window.Scale : 1f;
        return ((int)(l + (12 * s)), (int)t, (int)((FindBarWidth - 150) * s), (int)(b - t));
    }

    private void PrepareFindBar()
    {
        if (_findBar is not null && Window.Width > 0 && Window.Height > 0)
        {
            _findBar.Prepare(Window.Width, Window.Height, Window.Scale > 0 ? Window.Scale : 1f, _host.Now);
        }
    }

    private void BuildFindBar()
    {
        var dark = Appearance.ColorScheme == OnePlatform.ColorScheme.Dark;
        _findBarDark = dark;
        var bar = _host.Drawer.CreateScreen(FindBarHtml(dark), null);
        _findBar = bar;
        _screen.Bar = bar;

        PrepareFindBar();
    }

    // The bar follows the system's light or dark scheme with the neutral tokens the kit uses, so it sits well on either page.
    private string FindBarHtml(bool dark)
    {
        var bg = dark ? "#09090b" : "#ffffff";
        var fg = dark ? "#fafafa" : "#09090b";
        var muted = dark ? "#a1a1aa" : "#71717a";
        var border = dark ? "#27272a" : "#e4e4e7";
        var none = _findQuery.Length > 0 && _findCount == 0;
        var count = _findQuery.Length == 0 ? "" : _findCount == 0 ? "No results" : $"{_findActive + 1}/{_findCount}";
        var field = _findFocus == FindFieldFocus;
        var caret = field ? $"<span style=\"display:inline-block;width:1px;height:16px;margin-left:1px;background:{fg}\"></span>" : "";
        var preedit = _findPreedit.Length == 0 ? "" : $"<span style=\"text-decoration:underline\">{WebUtility.HtmlEncode(_findPreedit)}</span>";
        var query = _findQuery.Length == 0 && _findPreedit.Length == 0
            ? (field ? caret : "") + $"<span style=\"color:{muted}\">Find in page</span>"
            : WebUtility.HtmlEncode(_findQuery) + preedit + caret;
        var icon = (string path) => $"<svg width=\"16\" height=\"16\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"{fg}\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\">{path}</svg>";
        var ring = dark ? "#d4d4d8" : "#a1a1aa";
        var button = (string id, string label, int part, string path) =>
            $"<div id=\"{id}\" role=\"button\" aria-label=\"{label}\" style=\"width:{FindButton}px;height:{FindButton}px;margin-left:{FindGap}px;display:flex;align-items:center;justify-content:center;border-radius:6px;box-sizing:border-box;"
            + (_findFocus == part ? $"border:2px solid {ring}" : "") + $"\">{icon(path)}</div>";
        return "<!doctype html><html><head><style>html,body{margin:0;background:transparent}</style></head><body>"
            + $"<div id=\"findbar\" role=\"search\" aria-label=\"Find in page\" style=\"position:fixed;top:{FindBarTop}px;right:{FindBarRight}px;width:{FindBarWidth}px;height:{FindBarHeight}px;box-sizing:border-box;"
            + $"display:flex;align-items:center;padding:0 6px 0 12px;background:{bg};color:{fg};border:1px solid {border};border-radius:8px;"
            + "box-shadow:0 4px 12px rgba(0,0,0,0.15);font:14px/20px system-ui,'Segoe UI',sans-serif\">"
            + $"<div id=\"query\" role=\"searchbox\" aria-label=\"Find in page\" style=\"flex:1;min-width:0;overflow:hidden;white-space:nowrap;display:flex;align-items:center;justify-content:flex-start\"><div style=\"white-space:pre\">{query}</div></div>"
            + $"<div id=\"count\" role=\"status\" style=\"color:{(none ? "#dc2626" : muted)};font-size:13px;white-space:nowrap;margin:0 4px\">{count}</div>"
            + button("prev", "Previous match", FindPrevFocus, "<path d=\"m18 15-6-6-6 6\"/>")
            + button("next", "Next match", FindNextFocus, "<path d=\"m6 9 6 6 6-6\"/>")
            + button("close", "Close find bar", FindCloseFocus, "<path d=\"M18 6 6 18\"/><path d=\"m6 6 12 12\"/>")
            + "</div></body></html>";
    }

    // The window's colour scheme changed or the window resized: the bar follows.
    private void RefreshFindBar()
    {
        if (!_findOpen)
        {
            return;
        }

        if ((Appearance.ColorScheme == OnePlatform.ColorScheme.Dark) != _findBarDark)
        {
            BuildFindBar();
        }
        else
        {
            PrepareFindBar();
        }
    }

    /// <summary>
    /// The open find bar for the accessibility tree, or null when it is closed: its boxes in device pixels, the text it holds, what the count says, which control has the
    /// keyboard, and what a screen reader's request to each does.
    /// </summary>
    internal FindBarAccess? FindBarForAccessibility()
    {
        if (!_findOpen)
        {
            return null;
        }

        var (l, t, r, b) = FindBarBox();
        var s = Window.Scale > 0 ? Window.Scale : 1f;
        Box At(float right, float width) => ((int)(right - width), (int)(t + (((b - t) - (FindButton * s)) / 2)), (int)width, (int)(FindButton * s));
        var inner = r - (FindPad * s);
        var close = At(inner, FindButton * s);
        var next = At(inner - ((FindButton + FindGap) * s), FindButton * s);
        var prev = At(inner - (2 * (FindButton + FindGap) * s), FindButton * s);
        var field = ((int)(l + (12 * s)), (int)t, (int)((FindBarWidth - 150) * s), (int)(b - t));
        var spoken = _findQuery.Length == 0 ? "" : _findCount == 0 ? "No results" : $"{_findActive + 1} of {_findCount}";
        return new FindBarAccess(((int)l, (int)t, (int)(r - l), (int)(b - t)), field, prev, next, close, _findQuery, spoken, _findFocus,
            FocusPart: part =>
            {
                if (part < 0 || part >= FindFocusCount)
                {
                    return false;
                }

                _findFocus = part;
                AfterFindChange();
                return true;
            },
            Press: FindPress,
            SetQuery: text =>
            {
                _findQuery = text;
                _findPreedit = "";
                RunFind();
                return true;
            });
    }
}

/// <summary>A box in device pixels: left, top, width, height.</summary>
internal readonly record struct Box(int X, int Y, int W, int H)
{
    public static implicit operator Box((int X, int Y, int W, int H) t) => new(t.X, t.Y, t.W, t.H);
}

/// <summary>What the accessibility tree shows of the find bar (see <see cref="AppWindow.FindBarForAccessibility"/>). The part numbers are the bar's own: 0 field, 1 previous, 2 next, 3 close.</summary>
internal sealed record FindBarAccess(Box Bar, Box Field, Box Previous, Box Next, Box Close, string Query, string Count, int FocusedPart, Func<int, bool> FocusPart, Func<int, bool> Press, Func<string, bool> SetQuery);
