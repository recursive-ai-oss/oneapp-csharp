using System.Runtime.Versioning;

namespace OneApp.Browser;

/// <summary>
/// Events a component can send to a shell that shows it in a window (a desktop-style web shell, for example). They are bubbling, composed <c>CustomEvent</c>s
/// on the custom element, so a page that is not such a shell ignores them. Call on the UI thread.
/// </summary>
[SupportedOSPlatform("browser")]
public static class OsWindowEvents
{
    /// <summary>Retitles the window the element is shown in (<c>os-window-title</c>).</summary>
    /// <param name="host">The element's host.</param>
    /// <param name="title">The new title.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void SetTitle(ElementHost host, string title)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(title);
        host.EmitJson("os-window-title", $"{{\"title\":{Quote(title)}}}");
    }

    /// <summary>Tells the shell the component is busy and whether it needs a person (<c>os-window-activity</c>).</summary>
    /// <param name="host">The element's host.</param>
    /// <param name="busy">New busy state, or <see langword="null"/> to leave it unchanged.</param>
    /// <param name="attention">New attention state, or <see langword="null"/> to leave it unchanged. Raise it only when a person is needed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
    public static void SetActivity(ElementHost host, bool? busy = null, bool? attention = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        var parts = new List<string>(2);
        if (busy is { } b)
        {
            parts.Add($"\"busy\":{(b ? "true" : "false")}");
        }

        if (attention is { } a)
        {
            parts.Add($"\"attention\":{(a ? "true" : "false")}");
        }

        host.EmitJson("os-window-activity", "{" + string.Join(',', parts) + "}");
    }

    /// <summary>Saves JSON with the window so the shell can hand it back after a reload (<c>os-window-state</c>).</summary>
    /// <param name="host">The element's host.</param>
    /// <param name="stateJson">Any valid JSON text.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void SaveState(ElementHost host, string stateJson)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(stateJson);
        host.EmitJson("os-window-state", $"{{\"state\":{stateJson}}}");
    }

    /// <summary>Binds the desktop the window is on to a swarm, or clears the binding (<c>os-desktop-bind</c>).</summary>
    /// <param name="host">The element's host.</param>
    /// <param name="swarm">The swarm URI, or <see langword="null"/> to clear.</param>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
    public static void BindDesktop(ElementHost host, string? swarm)
    {
        ArgumentNullException.ThrowIfNull(host);
        host.EmitJson("os-desktop-bind", swarm is null ? "{\"swarm\":null}" : $"{{\"swarm\":{Quote(swarm)}}}");
    }

    private static string Quote(string s) => JsonText.Quote(s);
}
