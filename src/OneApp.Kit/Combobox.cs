using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One choice of a <see cref="Combobox"/>: the <see cref="Value"/> the app gets and the <see cref="Label"/> the person sees and searches.</summary>
/// <param name="Value">What <see cref="Combobox.Value"/> holds when this choice is picked.</param>
/// <param name="Label">The text shown in the list and in the field once picked.</param>
/// <param name="Disabled">Whether the choice is dimmed, skipped by the keys and cannot be picked.</param>
public sealed record ComboboxOption(string Value, string Label, bool Disabled = false)
{
    internal string Key => Value;
}

/// <summary>
/// A text field with a list of suggestions under it: typing narrows the list and picking one fills the field and sets <see cref="Value"/>. Use it to choose one value
/// from a long list that is quicker to search than to scroll (use <see cref="SelectBox"/> for a short one).
/// </summary>
/// <remarks>
/// Follows the WAI-ARIA combobox pattern with list autocomplete: the field is <c>role="combobox"</c> with <c>aria-expanded</c>, <c>aria-controls</c> and
/// <c>aria-activedescendant</c>; the popup is a <c>role="listbox"</c> of <c>role="option"</c> items, the picked one <c>aria-selected</c>. Focus stays in the field. Down and Up Arrow open
/// the list and move the highlight, Enter picks the highlighted option, Escape closes the list and puts back the picked option's text, Tab and moving focus away close it.
/// A click on the field or the chevron opens the list. Choices are matched by their label, ignoring case, anywhere in it. The component keeps its own value, so it works without a
/// parent; a parent that owns it passes <see cref="Value"/> and <see cref="OnValueChange"/>. All members are for the UI thread.
/// </remarks>
public partial class Combobox
{
    private const double RowHeight = 28;
    private const double ListPadding = 4;
    private readonly string _listId = OverlayIds.Next("kit-combobox");

    /// <summary>The choices, in display order. Required.</summary>
    [Param(Required = true)]
    public partial IReadOnlyList<ComboboxOption> Options { get; set; }

    /// <summary>The picked option's <see cref="ComboboxOption.Value"/>, or null for none.</summary>
    [Param]
    public partial string? Value { get; set; }

    /// <summary>Called with the new value after the person picks an option.</summary>
    [Param]
    public partial Action<string?>? OnValueChange { get; set; }

    /// <summary>The hint shown while the field is empty.</summary>
    [Param]
    public partial string? Placeholder { get; set; }

    /// <summary>What the list says when nothing matches. Default "No items found."</summary>
    [Param]
    public partial string EmptyText { get; set; }

    /// <summary>The field's width as a CSS length; the list is as wide. Default <c>16rem</c>.</summary>
    [Param]
    public partial string Width { get; set; }

    /// <summary>Whether the field is dimmed and cannot be used.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>The field's element id, for a <see cref="Label"/>'s <c>For</c>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The field's accessible name when there is no label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Whether the list is showing. The component opens and closes it itself; a parent may start it open or force it.</summary>
    [Param]
    public partial bool Open { get; set; }

    /// <summary>Called with the new state after the list opens or closes.</summary>
    [Param]
    public partial Action<bool>? OnOpenChange { get; set; }

    [State]
    private partial bool Typing { get; set; }

    [State]
    private partial string Query { get; set; }

    [State]
    private partial int ActiveIndex { get; set; }

    private ElementRef Wrapper { get; } = new();

    private ElementRef List { get; } = new();

    private string? SelectedLabel => Options.FirstOrDefault(o => o.Value == Value)?.Label;

    private string Text => Typing ? Query : SelectedLabel ?? "";

    private IReadOnlyList<ComboboxOption> Shown => Typing && Query.Length > 0
        ? Options.Where(o => o.Label.Contains(Query, StringComparison.CurrentCultureIgnoreCase)).ToList()
        : Options;

    private string? ActiveId => Open && ActiveIndex >= 0 && ActiveIndex < Shown.Count ? _listId + "-" + ActiveIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

    private string ListId => _listId;

    /// <summary>Creates an empty combobox; the parent's arguments replace the placeholders before the first build.</summary>
    public Combobox()
    {
        Options = [];
        EmptyText = "No items found.";
        Width = "16rem";
        Query = "";
        ActiveIndex = -1;
    }

    private string OptionId(int index) => _listId + "-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void OpenList()
    {
        if (Disabled || Open)
        {
            return;
        }

        SetOpen(true);
        ActiveIndex = SelectedIndex();
    }

    private void SetOpen(bool open)
    {
        if (Open != open)
        {
            Open = open;
            OnOpenChange?.Invoke(open);
        }
    }

    private int SelectedIndex()
    {
        IReadOnlyList<ComboboxOption> shown = Shown;
        for (int i = 0; i < shown.Count; i++)
        {
            if (shown[i].Value == Value && !shown[i].Disabled)
            {
                return i;
            }
        }

        return NextEnabled(-1, 1);
    }

    // The next enabled option from `from` in direction `dir`, or -1 when there is none that way.
    private int NextEnabled(int from, int dir)
    {
        IReadOnlyList<ComboboxOption> shown = Shown;
        for (int i = from + dir; i >= 0 && i < shown.Count; i += dir)
        {
            if (!shown[i].Disabled)
            {
                return i;
            }
        }

        return -1;
    }

    private void Close()
    {
        SetOpen(false);
        Typing = false;
        Query = "";
        ActiveIndex = -1;
    }

    private void Clicked() => OpenList();

    private void ChevronClicked()
    {
        if (Open)
        {
            Close();
        }
        else
        {
            OpenList();
        }
    }

    // The field's text, written by the person typing (which filters and opens the list) and read from the picked option or the typed query.
    private string FieldText
    {
        get => Text;
        set
        {
            if (value == Text)
            {
                return;
            }

            Typing = true;
            Query = value ?? "";
            SetOpen(true);
            ActiveIndex = NextEnabled(-1, 1);
        }
    }

    private void Keys(KeyboardEvent e)
    {
        switch (e.Key)
        {
            case "ArrowDown":
                e.PreventDefault();
                if (!Open)
                {
                    OpenList();
                }
                else if (NextEnabled(ActiveIndex, 1) is int down and >= 0)
                {
                    Activate(down);
                }

                break;
            case "ArrowUp":
                e.PreventDefault();
                if (!Open)
                {
                    OpenList();
                    ActiveIndex = NextEnabled(Shown.Count, -1);
                }
                else if (NextEnabled(ActiveIndex < 0 ? Shown.Count : ActiveIndex, -1) is int up and >= 0)
                {
                    Activate(up);
                }

                break;
            case "Enter" when Open:
                e.PreventDefault();
                if (ActiveIndex >= 0 && ActiveIndex < Shown.Count)
                {
                    Pick(Shown[ActiveIndex]);
                }

                break;
            case "Escape" when Open:
                e.PreventDefault();
                e.StopPropagation();
                Close();
                break;
            case "Tab":
                Close();
                break;
        }
    }

    private void Activate(int index)
    {
        ActiveIndex = index;
        if (List.IsBound && Context.HasQueries && List.GetScrollMetrics() is { } m)
        {
            // Keep the highlighted option in view: the list scrolls, the field keeps focus. Options are RowHeight high inside the list's own padding.
            double top = ListPadding + (index * RowHeight);
            if (top - ListPadding < m.ScrollTop)
            {
                List.ScrollTop = top - ListPadding;
            }
            else if (top + RowHeight + ListPadding > m.ScrollTop + m.ClientHeight)
            {
                List.ScrollTop = top + RowHeight + ListPadding - m.ClientHeight;
            }
        }
    }

    private void Pick(ComboboxOption option)
    {
        if (option.Disabled)
        {
            return;
        }

        Value = option.Value;
        OnValueChange?.Invoke(option.Value);
        Close();
    }

    private void FocusedOut(FocusEvent e)
    {
        if (Open && (e.RelatedTarget == 0 || !Wrapper.Contains(e.RelatedTarget)))
        {
            Close();
        }
    }

    // A press on the list or chevron must not take focus from the field.
    private static void KeepFocus(MouseEvent e) => e.PreventDefault();
}
