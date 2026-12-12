namespace OneApp.Kit;

/// <summary>One answer a person can choose in a <see cref="Questionnaire"/>.</summary>
/// <param name="Value">The value reported for the answer.</param>
/// <param name="Label">The text shown for it.</param>
/// <param name="Description">A line of explanation under the label, or null.</param>
public sealed record QuestionnaireChoice(string Value, string Label, string? Description = null);

/// <summary>One step of a <see cref="Questionnaire"/>.</summary>
public sealed class QuestionnaireQuestion
{
    /// <summary>The key the answers are reported under. Unique within a questionnaire.</summary>
    public string Name { get; init; } = "";

    /// <summary>The question.</summary>
    public string Title { get; init; } = "";

    /// <summary>Help under the question, or null.</summary>
    public string? Description { get; init; }

    /// <summary>The fixed choices; empty for a freeform-only question.</summary>
    public IReadOnlyList<QuestionnaireChoice> Choices { get; init; } = [];

    /// <summary>Whether more than one choice can be chosen (checkboxes instead of radios).</summary>
    public bool Multiple { get; init; }

    /// <summary>Whether the question needs an answer: it cannot be skipped and the person cannot go on without one.</summary>
    public bool Required { get; init; }

    /// <summary>Whether a text field is offered besides the choices; its text is an answer too.</summary>
    public bool Freeform { get; init; }

    /// <summary>The placeholder of the freeform field.</summary>
    public string? Placeholder { get; init; }
}
