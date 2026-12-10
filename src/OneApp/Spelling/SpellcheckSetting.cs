namespace OneApp;

/// <summary>
/// Whether the app's text fields are spell checked, and in which language when the app does not leave that to the system. Pass it as
/// <see cref="AppOptions.Spellcheck"/>. A field, or a part of the page, opts out with the <c>spellcheck="false"</c> attribute whatever this says.
/// </summary>
public readonly record struct SpellcheckSetting
{
    private readonly string? _language;
    private readonly bool _off;

    private SpellcheckSetting(bool off, string? language) => (_off, _language) = (off, language);

    /// <summary>On, in the language the element's <c>lang</c> names, else the user's language, else English. The default.</summary>
    public static SpellcheckSetting On => default;

    /// <summary>No spell checking: nothing is checked and the edit menu offers no suggestions.</summary>
    public static SpellcheckSetting Off => new(true, null);

    /// <summary>On, with <paramref name="language"/> for text whose element names no language.</summary>
    /// <param name="language">A BCP 47 tag such as <c>de-DE</c>.</param>
    /// <returns>The setting.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is null or white space.</exception>
    public static SpellcheckSetting ForLanguage(string language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            throw new ArgumentException("A language tag such as 'de-DE' is needed; use SpellcheckSetting.On to follow the system language.", nameof(language));
        }

        return new SpellcheckSetting(false, language.Trim());
    }

    /// <summary>True unless the setting is <see cref="Off"/>.</summary>
    public bool IsOn => !_off;

    /// <summary>The language given to <see cref="ForLanguage"/>, or null when the system's is used.</summary>
    public string? Language => _language;
}

/// <summary>What <see cref="AppHost.SpellcheckStatus"/> says about spell checking.</summary>
public enum SpellcheckState
{
    /// <summary>Switched off by <see cref="AppOptions.Spellcheck"/>, or the page is not a desktop one (a browser checks for itself).</summary>
    Off,

    /// <summary>No field has asked yet; a checker is created for the first language that does.</summary>
    Waiting,

    /// <summary>A checker is working for <see cref="SpellcheckStatus.Language"/>.</summary>
    Active,

    /// <summary>The system has no spell checker or no dictionary for the language; <see cref="SpellcheckStatus.Reason"/> says which. Fields are left unmarked.</summary>
    Unavailable,
}

/// <summary>The state of spell checking and, when it cannot work, why.</summary>
/// <param name="State">The state.</param>
/// <param name="Language">The language of the last checker created or refused, empty before one.</param>
/// <param name="Reason">Why <see cref="SpellcheckState.Unavailable"/>, in words for a person; empty otherwise.</param>
public readonly record struct SpellcheckStatus(SpellcheckState State, string Language, string Reason);
