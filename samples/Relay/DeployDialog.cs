using System.Text.RegularExpressions;
using OneApp.Kit;
using OneUI.Components;

namespace Relay;

/// <summary>
/// The form for a new deployment, in a modal dialog. Nothing is checked until the first press of Deploy; after that each field shows what is wrong with it
/// as the person types. The component exists only while the dialog is open, so every opening starts with an empty form.
/// </summary>
public partial class DeployDialog
{
    /// <summary>Called with the service, environment, branch and notes when the form is valid.</summary>
    [Param]
    public partial Action<string, string, string, string>? OnSubmit { get; set; }

    /// <summary>Called when the dialog should close, whether or not anything was submitted.</summary>
    [Param]
    public partial Action? OnClose { get; set; }

    [State]
    private partial string Branch { get; set; }

    [State]
    private partial string Notes { get; set; }

    [State]
    private partial bool Confirm { get; set; }

    [State]
    private partial bool Show { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>The chosen service.</summary>
    public SelectModel Service { get; } = new("");

    /// <summary>The chosen environment.</summary>
    public SelectModel Env { get; } = new("staging");

    /// <summary>Creates the form with staging selected.</summary>
    public DeployDialog()
    {
        Branch = "";
        Notes = "";
        Service.ValueChanged += _ => Revision++;
        Env.ValueChanged += _ => Revision++;
    }

    private string? ServiceError => string.IsNullOrEmpty(Service.Value) ? "Choose a service." : null;

    private string? BranchError => Branch.Trim().Length == 0 ? "Branch is required." : BranchPattern().IsMatch(Branch.Trim()) ? null : "Use letters, digits and / . _ - only.";

    private string? ConfirmError => Env.Value == "production" && !Confirm ? "Confirm to deploy to production." : null;

    private void DialogChanged(bool open)
    {
        if (!open)
        {
            Close();
        }
    }

    private void Close() => OnClose?.Invoke();

    private void Keys(KeyboardEvent e)
    {
        if (e.Key == "Enter" && !e.Modifiers.HasFlag(EventModifiers.Shift))
        {
            // Submitting can remove this very dialog; the key must not go on to listeners above it.
            e.StopPropagation();
            Submit();
        }
    }

    private void Submit()
    {
        Show = true;
        if (ServiceError is null && BranchError is null && ConfirmError is null)
        {
            OnSubmit?.Invoke(Service.Value!, Env.Value!, Branch.Trim(), Notes.Trim());
            Close();
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9/._-]+$")]
    private static partial Regex BranchPattern();
}
