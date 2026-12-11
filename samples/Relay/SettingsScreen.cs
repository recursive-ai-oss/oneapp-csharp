using OneApp.Kit;
using OneUI.Components;

namespace Relay;

/// <summary>Profile form with validation, appearance (dark mode and an accent colour) and notification switches.</summary>
public partial class SettingsScreen
{
    /// <summary>Whether the app is dark.</summary>
    [Param]
    public partial bool Dark { get; set; }

    /// <summary>Called when the dark switch is flipped.</summary>
    [Param]
    public partial Action<bool>? OnDarkChange { get; set; }

    /// <summary>The accent colour name: blue, green, violet or neutral.</summary>
    [Param]
    public partial string Accent { get; set; }

    /// <summary>Called when another accent is picked.</summary>
    [Param]
    public partial Action<string>? OnAccentChange { get; set; }

    /// <summary>The language tag in use: en or ar.</summary>
    [Param]
    public partial string Language { get; set; }

    /// <summary>Called when another language is picked.</summary>
    [Param]
    public partial Action<string>? OnLanguageChange { get; set; }

    [State]
    private partial Strings T { get; set; }

    [State]
    private partial string Name { get; set; }

    [State]
    private partial string Email { get; set; }

    [State]
    private partial bool Tried { get; set; }

    [State]
    private partial bool NotifyFailures { get; set; }

    [State]
    private partial bool NotifyDigest { get; set; }

    [State]
    private partial bool NotifyMentions { get; set; }

    /// <summary>The accent picker's state.</summary>
    public SelectModel AccentModel { get; } = new("blue");

    /// <summary>The language picker's state.</summary>
    public SelectModel LanguageModel { get; } = new("en");

    /// <summary>Creates the screen with the sample person's details.</summary>
    public SettingsScreen()
    {
        Accent = "blue";
        Language = "en";
        T = Strings.Current;
        Name = "Maya Chen";
        Email = "maya@acme.dev";
        NotifyFailures = true;
        NotifyMentions = true;
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        AccentModel.Value = Accent;
        AccentModel.ValueChanged += OnPicked;
        LanguageModel.Value = Language;
        LanguageModel.ValueChanged += OnLanguagePicked;
        T = Strings.Current;
        Strings.Changed += OnLanguage;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        AccentModel.ValueChanged -= OnPicked;
        LanguageModel.ValueChanged -= OnLanguagePicked;
        Strings.Changed -= OnLanguage;
    }

    private void OnLanguage(Strings strings) => T = strings;

    private void OnLanguagePicked(string? value)
    {
        if (value is not null && value != Language)
        {
            OnLanguageChange?.Invoke(value);
        }
    }

    private void OnPicked(string? value)
    {
        if (value is not null && value != Accent)
        {
            OnAccentChange?.Invoke(value);
        }
    }

    // The strings come in as an argument so the template re-reads the message when the language changes.
    private string? NameError(Strings t) => Name.Trim().Length == 0 ? t.SettingsNameRequired : null;

    private string? EmailError(Strings t) => Email.Trim().Length == 0 ? t.SettingsEmailRequired : !LooksLikeEmail(Email.Trim()) ? t.SettingsEmailInvalid : null;

    private void Save()
    {
        Tried = true;
        if (NameError(T) is null && EmailError(T) is null)
        {
            Toast.Success(T.SettingsSaved, $"{Name.Trim()} <{Email.Trim()}>");
        }
        else
        {
            Toast.Error(T.SettingsNotSaved, T.SettingsFixFields);
        }
    }

    private static bool LooksLikeEmail(string text)
    {
        int at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == text.LastIndexOf('@') && text.IndexOf('.', at) > at + 1 && !text.EndsWith('.') && !text.Contains(' ', StringComparison.Ordinal);
    }
}
