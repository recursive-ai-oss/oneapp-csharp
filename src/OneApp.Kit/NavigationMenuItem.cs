using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One entry of a <see cref="NavigationMenu"/>. With <see cref="Href"/> it is a link; without, it is a trigger showing <see cref="Label"/> whose panel holds the default
/// slot (usually <see cref="NavigationMenuLink"/>s).
/// </summary>
/// <remarks>Must sit in a <see cref="NavigationMenu"/> that shares its <see cref="Model"/>, in display order. See <see cref="NavigationMenu"/> for the keyboard. All members are for the UI thread.</remarks>
public partial class NavigationMenuItem
{
    private IDisposable? _timer;
    private Action? _changed;
    private NavigationMenuModel? _subscribed;

    /// <summary>The shared menu state. Required.</summary>
    [Param(Required = true)]
    public partial NavigationMenuModel Model { get; set; }

    /// <summary>The text of the trigger or link.</summary>
    [Param]
    public partial string Label { get; set; }

    /// <summary>Identifies the item in <see cref="NavigationMenuModel.Value"/>; defaults to <see cref="Label"/> when null.</summary>
    [Param]
    public partial string? Value { get; set; }

    /// <summary>Where a plain link goes; null makes the item a trigger with a panel.</summary>
    [Param]
    public partial string? Href { get; set; }

    /// <summary>Whether a plain link is the current page (sets <c>aria-current="page"</c> and a highlight).</summary>
    [Param]
    public partial bool Active { get; set; }

    /// <summary>Whether the entry is dimmed and skipped by the keys.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The width of the panel's content as a CSS length. Default <c>24rem</c>.</summary>
    [Param]
    public partial string ContentWidth { get; set; }

    /// <summary>Called when a plain link is followed.</summary>
    [Param]
    public partial Action? OnSelect { get; set; }

    /// <summary>Milliseconds the pointer rests on a trigger before its panel opens. Default 200.</summary>
    [Param]
    public partial int OpenDelay { get; set; }

    /// <summary>Milliseconds after the pointer leaves before the panel closes. Default 150.</summary>
    [Param]
    public partial int CloseDelay { get; set; }

    [State]
    private partial int Revision { get; set; }

    private ElementRef Trigger { get; } = new();

    private ElementRef Panel { get; } = new();

    private ElementRef Wrapper { get; } = new();

    private string Key => Value ?? Label;

    private bool IsLink => Href is not null;

    private bool Open => Revision >= 0 && !IsLink && Model.Value == Key;

    private string PanelId => "nav-panel-" + Key.Replace(' ', '-');

    /// <summary>Creates an item with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public NavigationMenuItem()
    {
        Model = new NavigationMenuModel();
        Label = "";
        ContentWidth = "24rem";
        OpenDelay = 200;
        CloseDelay = 150;
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _subscribed.Register(this);
        _changed = () => Revision++;
        _subscribed.Changed += _changed;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        CancelTimer();
        _focusTimer?.Dispose();
        if (_subscribed is not null)
        {
            _subscribed.Unregister(this);
            _subscribed.Changed -= _changed;
        }
    }

    private void TriggerClicked()
    {
        CancelTimer();
        Model.Value = Open ? null : Key;
    }

    private void LinkClicked() => OnSelect?.Invoke();

    private void Entered()
    {
        CancelTimer();
        if (IsLink || Disabled || Open)
        {
            return;
        }

        // While some other panel is open the hover switches at once; otherwise it waits.
        Schedule(Model.Value is not null ? 0 : OpenDelay, () => Model.Value = Key);
    }

    private void Left()
    {
        CancelTimer();
        if (Open)
        {
            Schedule(CloseDelay, () =>
            {
                if (Model.Value == Key)
                {
                    Model.Value = null;
                }
            });
        }
    }

    private void Schedule(int delayMs, Action apply)
    {
        void Run()
        {
            _timer = null;
            apply();
        }

        if (delayMs > 0)
        {
            TimeSpan delay = TimeSpan.FromMilliseconds(delayMs);
            _timer = Context.HasScheduler ? SetTimeout(delay, Run) : KitTimers.After(delay, Run);
            if (_timer is not null)
            {
                return;
            }
        }

        Run();
    }

    private void CancelTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void EntryKeys(KeyboardEvent e)
    {
        int at = Model.IndexOf(this);
        switch (e.Key)
        {
            case "ArrowRight":
                e.PreventDefault();
                Model.Neighbour(at, 1)?.FocusEntry();
                break;
            case "ArrowLeft":
                e.PreventDefault();
                Model.Neighbour(at, -1)?.FocusEntry();
                break;
            case "Home":
                e.PreventDefault();
                Model.First()?.FocusEntry();
                break;
            case "End":
                e.PreventDefault();
                Model.Last()?.FocusEntry();
                break;
            case "Escape" when Open:
                e.PreventDefault();
                Model.Value = null;
                break;
        }
    }

    private void FocusEntry()
    {
        if (Trigger.IsBound)
        {
            Trigger.Focus();
        }
    }

    private void PanelKeys(KeyboardEvent e)
    {
        if (e.Key == "Escape")
        {
            e.PreventDefault();
            e.StopPropagation();
            Model.Value = null;
            FocusEntry();
        }
    }

    private void Dismiss() => Model.Value = null;

    private void PanelShown()
    {
        // Opened from the keyboard: move into the panel's first link, as the disclosure pattern asks. A click or hover leaves focus where it is.
        if (_focusPanel && !FocusFirstLink())
        {
            // The native page does not list the new links as focusable until it has taken the commit that brought them.
            _focusTimer?.Dispose();
            TimeSpan soon = TimeSpan.FromMilliseconds(1);
            _focusTimer = Context.HasScheduler ? SetTimeout(soon, () => FocusFirstLink()) : KitTimers.After(soon, () => FocusFirstLink());
        }

        _focusPanel = false;
    }

    private bool FocusFirstLink() => Open && Panel.IsBound && Context.HasQueries && Panel.FocusFirstTabbable();

    private void PanelHidden()
    {
        // A panel that goes away while focus is inside it hands focus back to its trigger.
        if (_inside)
        {
            _inside = false;
            FocusEntry();
        }
    }

    private void PanelFocused() => _inside = true;

    private void WrapperFocusOut()
    {
        // Focus moving out of the item (Tab past the last link, or a click elsewhere that takes focus) closes the panel. Where focus went is asked after the
        // event: focus events also arrive while the panel's own elements are being removed, when the document cannot be queried.
        if (!Open)
        {
            return;
        }

        void Check()
        {
            if (Open && Context.HasQueries && Wrapper.IsBound)
            {
                int active = Context.GetActiveElement();
                if (active != 0 && !Wrapper.Contains(active))
                {
                    _inside = false;
                    Model.Value = null;
                }
            }
        }

        TimeSpan soon = TimeSpan.FromMilliseconds(1);
        _focusTimer?.Dispose();
        _focusTimer = Context.HasScheduler ? SetTimeout(soon, Check) : KitTimers.After(soon, Check);
    }

    private IDisposable? _focusTimer;

    private void TriggerKeysOpen(KeyboardEvent e)
    {
        if (e.Key is "Enter" or " ")
        {
            _focusPanel = true;
        }
        else if (e.Key == "ArrowDown" && !IsLink)
        {
            e.PreventDefault();
            e.StopPropagation();
            _focusPanel = true;
            if (Open)
            {
                PanelShown();
            }
            else
            {
                Model.Value = Key;
            }

            return;
        }

        EntryKeys(e);
    }

    private bool _focusPanel;

    private bool _inside;
}
