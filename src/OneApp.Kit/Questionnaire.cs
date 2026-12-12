using OneUI.Components;

namespace OneApp.Kit;

internal sealed class ChoiceRow
{
    public string Value { get; init; } = "";
    public string Label { get; init; } = "";
    public string? Description { get; init; }
    public string Letter { get; init; } = "";
    public bool Checked { get; init; }
}

/// <summary>
/// A multi-step form that asks one question at a time: single choice, several choices, a free text answer, or a question the person skips on purpose. It shows
/// "Question 2 of 3", moves with Previous, Skip and Next, checks that required questions are answered and reports the answers when the last step is submitted.
/// Choices can be picked by their letter (A, B, C) as well as by the pointer. Use it for an assistant's clarifying questions, onboarding and intake forms.
/// </summary>
/// <remarks>
/// The answers are reported by <see cref="OnSubmit"/> as a dictionary of question name to the values chosen (and the freeform text last); a skipped question has no entry.
/// This is a data-driven component: describe the steps with <see cref="Questions"/> rather than composing parts. All members are for the UI thread.
/// </remarks>
public partial class Questionnaire
{
    private readonly Dictionary<string, List<string>> _answers = [];
    private readonly Dictionary<string, string> _text = [];
    private readonly HashSet<string> _skipped = [];

    /// <summary>The steps, in order. Questions with no name or title are not shown.</summary>
    [Param]
    public partial IReadOnlyList<QuestionnaireQuestion> Questions { get; set; }

    /// <summary>Called with the answers when the last step is submitted and every required question is answered.</summary>
    [Param]
    public partial Action<IReadOnlyDictionary<string, IReadOnlyList<string>>>? OnSubmit { get; set; }

    /// <summary>The label of the last step's button. Default "Submit".</summary>
    [Param]
    public partial string SubmitLabel { get; set; }

    /// <summary>The accessible name of the group. Default "Questionnaire".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    [State]
    private partial int Index { get; set; }

    [State]
    private partial string? Error { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a questionnaire with no questions.</summary>
    public Questionnaire()
    {
        Questions = [];
        SubmitLabel = "Submit";
        AriaLabel = "Questionnaire";
    }

    private int Count => Questions.Count;

    private QuestionnaireQuestion? Current => Index >= 0 && Index < Count ? Questions[Index] : null;

    private bool IsFirst => Index == 0;

    private bool IsLast => Index >= Count - 1;

    private string Progress => $"Question {Index + 1} of {Count}";

    private string Role => Current?.Multiple == true ? "checkbox" : "radio";

    private string Hint => Current is null ? "" : Current.Required ? "Choose an answer to continue." : "Choose an answer or skip this question.";

    private string FreeText => Current is { } q && _text.TryGetValue(q.Name, out string? t) ? t : "";

    private bool HasChoices => Current is { Choices.Count: > 0 };

    private IReadOnlyList<ChoiceRow> Rows
    {
        get
        {
            _ = Revision;
            var list = new List<ChoiceRow>();
            if (Current is not { } q)
            {
                return list;
            }

            _answers.TryGetValue(q.Name, out List<string>? chosen);
            for (int i = 0; i < q.Choices.Count; i++)
            {
                QuestionnaireChoice c = q.Choices[i];
                list.Add(new ChoiceRow
                {
                    Value = c.Value,
                    Label = c.Label,
                    Description = c.Description,
                    Letter = i < 26 ? ((char)('A' + i)).ToString() : "",
                    Checked = chosen?.Contains(c.Value) == true,
                });
            }

            return list;
        }
    }

    private bool Answered(QuestionnaireQuestion q) =>
        (_answers.TryGetValue(q.Name, out List<string>? a) && a.Count > 0) || (_text.TryGetValue(q.Name, out string? t) && t.Length > 0);

    private void Pick(ChoiceRow row)
    {
        if (Current is not { } q)
        {
            return;
        }

        if (!_answers.TryGetValue(q.Name, out List<string>? list))
        {
            list = [];
            _answers[q.Name] = list;
        }

        if (q.Multiple)
        {
            if (!list.Remove(row.Value))
            {
                list.Add(row.Value);
            }
        }
        else
        {
            list.Clear();
            list.Add(row.Value);
            _text.Remove(q.Name);
        }

        _skipped.Remove(q.Name);
        Error = null;
        Revision++;
    }

    private void TextChanged(InputEvent e)
    {
        if (Current is not { } q)
        {
            return;
        }

        _text[q.Name] = e.Value;
        if (!q.Multiple && e.Value.Length > 0)
        {
            _answers.Remove(q.Name);
        }

        _skipped.Remove(q.Name);
        Error = null;
        Revision++;
    }

    private void Key(KeyboardEvent e)
    {
        if (e.Key.Length == 1 && !e.CtrlKey && !e.MetaKey && !e.AltKey && Current is not null)
        {
            int at = char.ToUpperInvariant(e.Key[0]) - 'A';
            IReadOnlyList<ChoiceRow> rows = Rows;
            if (at >= 0 && at < rows.Count)
            {
                e.PreventDefault();
                Pick(rows[at]);
            }
        }
    }

    private bool Check()
    {
        if (Current is { Required: true } q && !Answered(q))
        {
            Error = "Choose an answer to continue.";
            return false;
        }

        return true;
    }

    private void Previous()
    {
        if (!IsFirst)
        {
            Index--;
            Error = null;
        }
    }

    private void Skip()
    {
        if (Current is { Required: false } q)
        {
            _answers.Remove(q.Name);
            _text.Remove(q.Name);
            _skipped.Add(q.Name);
            Error = null;
            if (!IsLast)
            {
                Index++;
            }

            Revision++;
        }
    }

    private void Next()
    {
        if (Check() && !IsLast)
        {
            Index++;
        }
    }

    private void Submit()
    {
        if (!Check())
        {
            return;
        }

        foreach (QuestionnaireQuestion q in Questions)
        {
            if (q.Required && !Answered(q))
            {
                Index = Questions.ToList().IndexOf(q);
                Error = "Choose an answer to continue.";
                return;
            }
        }

        var result = new Dictionary<string, IReadOnlyList<string>>();
        foreach (QuestionnaireQuestion q in Questions)
        {
            var values = new List<string>();
            if (_answers.TryGetValue(q.Name, out List<string>? a))
            {
                values.AddRange(a);
            }

            if (_text.TryGetValue(q.Name, out string? t) && t.Length > 0)
            {
                values.Add(t);
            }

            if (values.Count > 0)
            {
                result[q.Name] = values;
            }
        }

        OnSubmit?.Invoke(result);
    }
}
