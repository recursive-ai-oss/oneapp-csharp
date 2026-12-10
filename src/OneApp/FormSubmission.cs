namespace OneApp;

/// <summary>A submitted form: its attributes and the entries the submission carries (HTML, "constructing the entry list").</summary>
public sealed class FormSubmission
{
    internal FormSubmission(string? id, string? action, string? method, IReadOnlyList<KeyValuePair<string, string>> entries)
    {
        Id = id;
        Action = action;
        Method = method;
        Entries = entries;
    }

    /// <summary>The form's <c>id</c>, or null.</summary>
    public string? Id { get; }

    /// <summary>The form's <c>action</c> attribute as written, or null. The page does not navigate to it.</summary>
    public string? Action { get; }

    /// <summary>The form's <c>method</c> attribute as written, or null.</summary>
    public string? Method { get; }

    /// <summary>The entries in tree order, after <c>formdata</c> listeners changed them. Names and values are as the controls hold them.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Entries { get; }

    /// <summary>The first value with this name, or null.</summary>
    /// <param name="name">The control's name.</param>
    public string? Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var e in Entries)
        {
            if (string.Equals(e.Key, name, StringComparison.Ordinal))
            {
                return e.Value;
            }
        }

        return null;
    }
}
