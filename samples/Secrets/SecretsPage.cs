using OneUI.Components;

namespace SecretsSample;

/// <summary>Shows what the secret round trip found.</summary>
public partial class SecretsPage
{
    [State]
    private partial string Result { get; set; }

    /// <summary>Starts with the state the first build reads.</summary>
    public SecretsPage() => Result = "working";

    /// <summary>Shows the outcome.</summary>
    /// <param name="text">One line.</param>
    public void Show(string text) => Result = text;
}
