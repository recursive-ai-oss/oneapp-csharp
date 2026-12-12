using OneApp;
using OneUI.Components;
using OnePlatform.Shell;

namespace PushSample;

/// <summary>A button to register, the token it got, and a log of every push event.</summary>
public partial class PushPage
{
    private AppHost? _host;

    [State]
    public partial string Log { get; set; }

    [State]
    public partial string Token { get; set; }

    /// <summary>Starts with an empty log and no token.</summary>
    public PushPage()
    {
        Log = "ready";
        Token = "none";
    }

    /// <summary>Subscribes to the shell's push events; do it before the window opens so a tap that started the app is seen.</summary>
    public void Attach(AppHost host)
    {
        _host = host;
        host.Shell.PushTokenChanged += t => Say("token " + t.Provider + " " + t.Value);
        host.Shell.PushReceived += m => Say($"received title={m.Title ?? "-"} body={m.Body ?? "-"} silent={m.IsSilent} data={Data(m)}");
        // A message whose data says fg=0 is kept to the page's log while the app is in front; any other shows its banner too.
        host.Shell.ShowPushInForeground = m =>
        {
            bool show = !(m.Data.TryGetValue("fg", out var fg) && fg == "0");
            Say("foreground-choice show=" + show);
            return show;
        };
        host.Shell.PushOpened += m => Say($"opened title={m.Title ?? "-"} body={m.Body ?? "-"} data={Data(m)}");
    }

    private static string Data(PushMessage m) => string.Join(",", m.Data.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));

    private void Say(string line)
    {
        Log = line + "\n" + Log;
        if (line.StartsWith("token ", StringComparison.Ordinal))
        {
            Token = line[6..];
        }

        Console.WriteLine("push: " + line);
    }

    /// <summary>Asks for notification permission and a token.</summary>
    public void Register() => _ = RegisterAsync();

    private async Task RegisterAsync()
    {
        try
        {
            var token = await _host!.Shell.RegisterForPushAsync();
            Say("registered " + token.Provider + " " + token.Value);
        }
        catch (Exception e) when (e is PushException or NotificationPermissionException or ShellUnavailableException)
        {
            Say("register failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void Unregister() => _ = UnregisterAsync();

    private async Task UnregisterAsync()
    {
        try
        {
            await _host!.Shell.UnregisterFromPushAsync();
            Token = "none";
            Say("unregistered");
        }
        catch (Exception e) when (e is PushException or ShellUnavailableException)
        {
            Say("unregister failed " + e.GetType().Name + ": " + e.Message);
        }
    }
}
