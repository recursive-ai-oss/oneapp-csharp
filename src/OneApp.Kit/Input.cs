using OneUI.Components;

namespace OneApp.Kit;

/// <summary>A single-line text field.</summary>
/// <remarks>
/// <see cref="Value"/> is the control's text. The control writes it when the person types and <see cref="OnValueChange"/> reports each
/// change; a parent that wants two-way binding passes <c>Value="{text}"</c> and <c>OnValueChange="{v => text = v}"</c>. All members are for the UI thread.
/// </remarks>
public partial class Input
{
    /// <summary>The text in the field.</summary>
    [Param]
    public partial string Value { get; set; }

    /// <summary>The HTML input type: <c>text</c> (the default), <c>email</c>, <c>password</c>, <c>search</c>, <c>url</c>, <c>tel</c>, <c>number</c>, <c>date</c>, <c>time</c>, <c>datetime-local</c>, <c>month</c>, <c>week</c> or <c>file</c>.
    /// On a phone the type picks the soft keyboard (<c>email</c>, <c>tel</c>, <c>url</c> and <c>number</c> each have their own) and a date or time field opens a picker when tapped; pass <c>inputmode</c> and <c>enterkeyhint</c> as plain attributes to override the keyboard.</summary>
    [Param]
    public partial string Type { get; set; }

    /// <summary>The hint shown while the field is empty, or null for none.</summary>
    [Param]
    public partial string? Placeholder { get; set; }

    /// <summary>The element id, so a <see cref="Label"/> can name it with <see cref="Label.For"/>; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The form field name, or null for none.</summary>
    [Param]
    public partial string? Name { get; set; }

    /// <summary>The accessible name for a field without a visible label; null for none.</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>The <c>id</c> of the element that describes the field (a hint or an error message); null for none.</summary>
    [Param]
    public partial string? AriaDescribedBy { get; set; }

    /// <summary>Whether the field is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the text can be selected and copied but not edited.</summary>
    [Param]
    public partial bool ReadOnly { get; set; }

    /// <summary>Whether the field must be filled in.</summary>
    [Param]
    public partial bool Required { get; set; }

    /// <summary>Whether the value is wrong: draws the destructive border and sets <c>aria-invalid</c>.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>Called with the new text after every edit.</summary>
    [Param]
    public partial Action<string>? OnValueChange { get; set; }

    /// <summary>Creates an empty text field.</summary>
    public Input()
    {
        Value = "";
        Type = "text";
    }

    private void Changed(InputEvent e) => OnValueChange?.Invoke(e.Value);
}
