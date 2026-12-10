using System.Globalization;
using System.Net;
using System.Text;
using OnePlatform;
using OneRender.Interaction;
using EventKind = OnePlatform.PlatformEventKind;

namespace OneApp;

// A menu shown as a popup window: the item list becomes a small HTML page, the popup is sized to fit it, and the keyboard and pointer are
// handled here rather than by DOM listeners, so the same code answers input from the window system and from the injector.
internal sealed class MenuPopup
{
    private const int RowHeight = 32;
    private readonly AppHost _host;
    private readonly Menu _menu;
    private int _active = -1;

    public MenuPopup(AppHost host, AppWindow parent, Menu menu, int x, int y)
    {
        if (menu.Items.Count == 0)
        {
            throw new ArgumentException("A menu needs at least one item.", nameof(menu));
        }

        _host = host;
        _menu = menu;
        var (w, h) = Measure();
        Window = host.OpenPopup(
            parent,
            new PopupOptions
            {
                Width = w,
                Height = h,
                AnchorX = x,
                AnchorY = y,
                Anchor = PopupEdge.TopLeft,
                Gravity = PopupEdge.BottomRight,
            },
            Html(fill: true),
            page => Paint(page));
    }

    public AppWindow Window { get; }

    public Menu Menu => _menu;

    // Picks a row as a click on it does (test and harness use).
    public bool PickItem(int index)
    {
        if (index < 0 || index >= _menu.Items.Count || _menu.Items[index] is not { Enabled: true, IsSeparator: false })
        {
            return false;
        }

        Pick(index);
        return true;
    }

    public bool IsOpen => !Window.IsClosed;

    public void Close()
    {
        if (IsOpen)
        {
            Window.Close();
        }
    }

    // Takes the keyboard and the pointer while the menu is open. True when the event was the menu's.
    public bool Intercept(in PlatformEvent e)
    {
        switch (e.Kind)
        {
            case EventKind.KeyDown:
                Key(e.Key);
                return true;
            case EventKind.KeyUp or EventKind.TextInput or EventKind.TextComposition:
                return true;
            case EventKind.PointerMoved when e.WindowId == Window.Window.Id:
                if (ItemAt(e.Y) is { } over && over != _active)
                {
                    SetActive(over);
                }

                return true;
            case EventKind.PointerButtonDown when e.WindowId == Window.Window.Id:
                return true;
            case EventKind.PointerButtonUp when e.WindowId == Window.Window.Id:
                if (e.Button == MouseButton.Left && ItemAt(e.Y) is { } picked)
                {
                    Pick(picked);
                }

                return true;
            case EventKind.PointerButtonDown:
                // A press in another window of the app is "clicked elsewhere": the menu goes away and the click is not passed on.
                Close();
                return true;
            default:
                return false;
        }
    }

    private void Key(Key key)
    {
        switch (key)
        {
            case OnePlatform.Key.Escape:
                Close();
                break;
            case OnePlatform.Key.ArrowDown:
                Move(1);
                break;
            case OnePlatform.Key.ArrowUp:
                Move(-1);
                break;
            case OnePlatform.Key.Home:
                SetActive(Next(-1, 1));
                break;
            case OnePlatform.Key.End:
                SetActive(Next(_menu.Items.Count, -1));
                break;
            case OnePlatform.Key.Enter or OnePlatform.Key.KeypadEnter or OnePlatform.Key.Space:
                if (_active >= 0)
                {
                    Pick(_active);
                }

                break;
        }
    }

    private void Move(int step) => SetActive(Next(_active < 0 ? (step > 0 ? -1 : _menu.Items.Count) : _active, step));

    // The next enabled item from a position in a direction, wrapping round; -1 when none is enabled.
    private int Next(int from, int step)
    {
        var n = _menu.Items.Count;
        for (var i = 1; i <= n; i++)
        {
            var at = (((from + i * step) % n) + n) % n;
            if (_menu.Items[at] is { Enabled: true, IsSeparator: false })
            {
                return at;
            }
        }

        return -1;
    }

    private void Pick(int index)
    {
        var item = _menu.Items[index];
        if (!item.Enabled || item.IsSeparator)
        {
            return;
        }

        // The menu is gone before the command runs, and the command runs outside the input dispatch, so it can open a dialog or another menu.
        Close();
        if (item.Click is { } click)
        {
            _host.Post(click);
        }
    }

    private int? ItemAt(float y)
    {
        for (var i = 0; i < _menu.Items.Count; i++)
        {
            if (Window.BoundsOf("mi" + i.ToString(CultureInfo.InvariantCulture)) is { } b && y >= b.Y && y < b.Y + b.H)
            {
                return _menu.Items[i] is { Enabled: true, IsSeparator: false } ? i : null;
            }
        }

        return null;
    }

    private void SetActive(int index)
    {
        _active = index;
        if (Window.Page is { } page)
        {
            Paint(page);
            Window.Invalidate();
        }
    }

    // Marks the active row; runs again whenever the page is made anew.
    private void Paint(InteractivePage page)
    {
        for (var i = 0; i < _menu.Items.Count; i++)
        {
            if (_menu.Items[i].IsSeparator)
            {
                continue;
            }

            var row = page.FindElement("mi" + i.ToString(CultureInfo.InvariantCulture));
            if (!row.IsNull)
            {
                page.ToggleClass(row, "active", i == _active);
            }
        }
    }

    // The size the menu needs: laid out once in a page wide enough for any label.
    private (int Width, int Height) Measure()
    {
        var screen = _host.Drawer.CreateScreen(Html(fill: false), null);
        screen.Prepare(1200, 1200, 1f, 0);
        var b = screen.BoundsOf("menu");
        var height = 8 + 2;
        foreach (var item in _menu.Items)
        {
            height += item.IsSeparator ? 9 : RowHeight;
        }

        return b is { } box ? ((int)Math.Ceiling(box.W), Math.Max((int)Math.Ceiling(box.H), height)) : (200, height);
    }

    private string Html(bool fill)
    {
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html><head><style>")
          .Append("html,body{margin:0;height:100%;background:#ffffff;color:#09090b;font-family:sans-serif;font-size:14px}")
          .Append("#menu{box-sizing:border-box;padding:4px;border:1px solid #e4e4e7;border-radius:6px;background:#ffffff;min-width:128px;")
          .Append(fill ? "width:100%;height:100%;display:block}" : "display:inline-block}")
          .Append(".item{display:flex;align-items:center;height:" + RowHeight + "px;box-sizing:border-box;padding:0 8px 0 24px;border-radius:4px;white-space:nowrap}")
          .Append(".item.active{background:#f4f4f5}")
          .Append(".item.off{opacity:.5}")
          .Append(".mark{width:6px;height:6px;border-radius:3px;background:#09090b;margin-left:-16px;margin-right:10px}")
          .Append(".sc{margin-left:auto;padding-left:24px;font-size:12px;color:#71717a;letter-spacing:.1em}")
          .Append(".sep{height:1px;background:#e4e4e7;margin:4px -4px}")
          .Append("</style></head><body><div id=\"menu\">");
        for (var i = 0; i < _menu.Items.Count; i++)
        {
            var item = _menu.Items[i];
            if (item.IsSeparator)
            {
                sb.Append("<div class=\"sep\" id=\"mi").Append(i).Append("\"></div>");
                continue;
            }

            sb.Append("<div class=\"item").Append(item.Enabled ? "" : " off").Append("\" id=\"mi").Append(i).Append("\">");
            if (item.Checked == true)
            {
                sb.Append("<span class=\"mark\"></span>");
            }

            sb.Append("<span>").Append(WebUtility.HtmlEncode(item.Label)).Append("</span>");
            if (!string.IsNullOrEmpty(item.Shortcut))
            {
                sb.Append("<span class=\"sc\">").Append(WebUtility.HtmlEncode(item.Shortcut)).Append("</span>");
            }

            sb.Append("</div>");
        }

        return sb.Append("</div></body></html>").ToString();
    }
}
