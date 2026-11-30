using OneUI.Components;

namespace OneApp.Kit.Tests;

/// <summary>The sign-in card the kit documentation shows.</summary>
public partial class SignIn
{
    [State]
    public partial bool Dark { get; set; }

    [State]
    public partial string Email { get; set; }

    public int Submitted { get; private set; }

    public SignIn() => Email = "";

    private void Submit() => Submitted++;
}
