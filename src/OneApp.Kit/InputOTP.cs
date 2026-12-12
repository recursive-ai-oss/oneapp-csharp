using OneUI.Components;

namespace OneApp.Kit;

/// <summary>The characters an <see cref="InputOTP"/> accepts.</summary>
public enum OtpPattern
{
    /// <summary>The digits 0 to 9; a phone shows its number pad.</summary>
    Digits,

    /// <summary>Letters (any script).</summary>
    Letters,

    /// <summary>Letters and digits.</summary>
    LettersAndDigits,

    /// <summary>Any character.</summary>
    Any,
}

internal sealed class OtpCell
{
    public int Key { get; init; }
    public string Text { get; init; } = "";
    public bool Active { get; init; }
    public bool First { get; init; }
    public bool Last { get; init; }
    public bool SeparatorBefore { get; init; }
}

/// <summary>
/// A one-time-code field: a row of boxes that fill as the person types, backed by one real text control so that paste, the operating system's
/// code autofill (<c>autocomplete="one-time-code"</c>) and assistive technology work as for any field. Typing adds characters, Backspace removes the last,
/// and pasting a code fills the boxes.
/// </summary>
/// <remarks>
/// The boxes are decoration (<c>aria-hidden</c>); the control carries <see cref="AriaLabel"/> and the value. The code is always edited at its end, so
/// there is no caret inside it. <see cref="Groups"/> splits the boxes into runs with a dash between them. All members are for the UI thread.
/// </remarks>
public partial class InputOTP
{
    /// <summary>How many characters the code has. Default 6.</summary>
    [Param]
    public partial int Length { get; set; }

    /// <summary>The code typed so far, at most <see cref="Length"/> characters accepted by <see cref="Pattern"/>.</summary>
    [Param]
    public partial string Value { get; set; }

    /// <summary>The characters accepted. Default <see cref="OtpPattern.Digits"/>.</summary>
    [Param]
    public partial OtpPattern Pattern { get; set; }

    /// <summary>The sizes of the groups of boxes, such as <c>[3, 3]</c> for two runs of three with a dash between; null or empty for one run. Sizes that do not add up to <see cref="Length"/> are filled out or cut.</summary>
    [Param]
    public partial int[]? Groups { get; set; }

    /// <summary>The element id of the underlying control, so a <see cref="Label"/> can name it; null for none.</summary>
    [Param]
    public partial string? Id { get; set; }

    /// <summary>The form field name, or null for none.</summary>
    [Param]
    public partial string? Name { get; set; }

    /// <summary>The accessible name of the control; null for none (use a <see cref="Label"/> with <see cref="Id"/>).</summary>
    [Param]
    public partial string? AriaLabel { get; set; }

    /// <summary>Whether the field is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the code is wrong: draws the boxes in the destructive colour and sets <c>aria-invalid</c>.</summary>
    [Param]
    public partial bool Invalid { get; set; }

    /// <summary>Called with the whole code after every change.</summary>
    [Param]
    public partial Action<string>? OnValueChange { get; set; }

    /// <summary>Called once with the code when it reaches <see cref="Length"/> characters.</summary>
    [Param]
    public partial Action<string>? OnComplete { get; set; }

    [State]
    private partial bool Focused { get; set; }

    /// <summary>Creates an empty six-digit field.</summary>
    public InputOTP()
    {
        Length = 6;
        Value = "";
    }

    private int Capacity => Math.Max(1, Length);

    private string InputMode => Pattern == OtpPattern.Digits ? "numeric" : "text";

    private IReadOnlyList<OtpCell> Cells
    {
        get
        {
            int n = Capacity;
            var list = new List<OtpCell>(n);
            string v = Value ?? "";
            int active = Math.Min(v.Length, n - 1);
            // Each group starts where the sizes before it end; whatever the sizes leave over joins the last group.
            var starts = new HashSet<int> { 0 };
            var ends = new HashSet<int> { n - 1 };
            int at = 0;
            foreach (int size in Groups ?? [])
            {
                at += Math.Max(0, size);
                if (at > 0 && at < n)
                {
                    starts.Add(at);
                    ends.Add(at - 1);
                }
            }

            for (int i = 0; i < n; i++)
            {
                list.Add(new OtpCell
                {
                    Key = i,
                    Text = i < v.Length ? v[i].ToString() : "",
                    Active = Focused && i == active,
                    First = starts.Contains(i),
                    Last = ends.Contains(i),
                    SeparatorBefore = i > 0 && starts.Contains(i),
                });
            }

            return list;
        }
    }

    private bool Allowed(char c) => Pattern switch
    {
        OtpPattern.Digits => c is >= '0' and <= '9',
        OtpPattern.Letters => char.IsLetter(c),
        OtpPattern.LettersAndDigits => char.IsLetterOrDigit(c),
        _ => !char.IsControl(c),
    };

    private string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        var sb = new System.Text.StringBuilder(Capacity);
        foreach (char c in text)
        {
            if (Allowed(c) && sb.Length < Capacity)
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    private void Set(string next)
    {
        if (next == Value)
        {
            return;
        }

        Value = next;
        OnValueChange?.Invoke(next);
        if (next.Length == Capacity)
        {
            OnComplete?.Invoke(next);
        }
    }

    // The code is edited at its end only, so every edit is applied here and the platform's own edit is cancelled; the control then always shows Value.
    private void Before(InputEvent e)
    {
        if (e.IsComposing || Disabled)
        {
            return;
        }

        string type = e.InputType;
        if (type.StartsWith("delete", StringComparison.Ordinal))
        {
            e.PreventDefault();
            if (type == "deleteContentBackward")
            {
                Set(Value.Length > 0 ? Value[..^1] : "");
            }
            else if (type is "deleteWordBackward" or "deleteSoftLineBackward" or "deleteHardLineBackward" or "deleteByCut" or "deleteContent")
            {
                Set("");
            }

            return;
        }

        if (type is "insertText" or "insertReplacementText" or "insertFromYank")
        {
            e.PreventDefault();
            string add = Clean(e.Data);
            if (type == "insertReplacementText" && add.Length > 0)
            {
                Set(add);
            }
            else if (add.Length > 0)
            {
                Set(Clean(Value + add));
            }
        }
        else if (type.StartsWith("insert", StringComparison.Ordinal))
        {
            // A paste or drop that reaches here carries its text in Data; one that does not is handled by the paste event.
            e.PreventDefault();
            string add = Clean(e.Data);
            if (add.Length > 0)
            {
                Set(add);
            }
        }
    }

    private void Pasted(ClipboardEvent e)
    {
        e.PreventDefault();
        if (Disabled)
        {
            return;
        }

        string add = Clean(e.ClipboardData.GetData("text/plain"));
        if (add.Length > 0)
        {
            Set(add);
        }
    }

    // A change the platform made without asking first (an autofill setting the control's value): take what is acceptable.
    private void Changed(InputEvent e) => Set(Clean(e.Value));

    private void FocusIn() => Focused = true;

    private void FocusOut() => Focused = false;
}
