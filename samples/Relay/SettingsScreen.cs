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

    /// <summary>Creates the screen with the sample person's details.</summary>
    public SettingsScreen()
    {
        Accent = "blue";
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
    }

    /// <inheritdoc />
    protected override void OnDisposed() => AccentModel.ValueChanged -= OnPicked;

    private void OnPicked(string? value)
    {
        if (value is not null && value != Accent)
        {
            OnAccentChange?.Invoke(value);
        }
    }

    private string? NameError => Name.Trim().Length == 0 ? "Name is required." : null;

    private string? EmailError => Email.Trim().Length == 0 ? "Email is required." : !LooksLikeEmail(Email.Trim()) ? "Enter an address like name@example.com." : null;

    private void Save()
    {
        Tried = true;
        if (NameError is null && EmailError is null)
        {
            Toast.Success("Profile saved", $"{Name.Trim()} <{Email.Trim()}>");
        }
        else
        {
            Toast.Error("Not saved", "Fix the highlighted fields first.");
        }
    }

    private static bool LooksLikeEmail(string text)
    {
        int at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == text.LastIndexOf('@') && text.IndexOf('.', at) > at + 1 && !text.EndsWith('.') && !text.Contains(' ', StringComparison.Ordinal);
    }
}
