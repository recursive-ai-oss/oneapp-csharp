using OneApp;
using OnePlatform;

// Posts a notification with two buttons through AppShell and logs what comes back, in toastproof-app.txt in the local application data folder:
//   START pid <pid> args <arguments>      every start, including a second one that hands over and ends
//   NOTIFIED pid <pid>                    the notification was accepted
//   ACTIVATED pid <pid> <id> <action>     NotificationActivated, once per click
//   HANDLED pid <pid> <label>             the button's own callback ran (only in the process that posted it)
// An app started from its application id gets no arguments, so a toastapp.args file next to the exe stands in: "<seconds to stay open>".
var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "toastproof-app.txt");
void Log(string line) => File.AppendAllText(log, line + Environment.NewLine);

var argsFile = Path.Combine(AppContext.BaseDirectory, "toastapp.args");
var stay = File.Exists(argsFile) && int.TryParse(File.ReadAllText(argsFile).Trim(), out var s) ? s : 20;
Log($"START pid {Environment.ProcessId} args {string.Join(' ', args)}");

var options = new AppOptions("<html><body><h1>Toast proof</h1></body></html>")
{
    Title = "Toast proof",
    Width = 400,
    Height = 200,
    AppId = "org.example.ToastProof",
    SingleInstance = true,
};
using var host = AppHost.CreateOrActivate(options, args);
if (host is null)
{
    return 0; // the running copy has the launch now
}

host.Shell.NotificationActivated += (id, action) => Log($"ACTIVATED pid {Environment.ProcessId} {id} {action}");

// A toast click that starts the app is not a start to notify from: the app was only opened to receive it.
var fromToast = args.Any(a => a.StartsWith("oneplatform-toast=", StringComparison.Ordinal));
// Windows keeps a toast back from an app whose window has the focus, so the notification waits for the caller to move the window away.
var notifyAt = Environment.TickCount64 + 4000;
var sent = fromToast;

async Task Post()
{
    try
    {
        await host.Shell.NotifyAsync(new AppNotification("Toast proof")
        {
            Id = "proof",
            Body = "Press a button.",
            Buttons = [("Accept", () => Log($"HANDLED pid {Environment.ProcessId} accept")), ("Decline", () => Log($"HANDLED pid {Environment.ProcessId} decline"))],
        });
        Log($"NOTIFIED pid {Environment.ProcessId}");
    }
    catch (Exception e)
    {
        Log($"FAILED pid {Environment.ProcessId} {e.GetType().Name}: {e.Message}");
    }
}

var end = Environment.TickCount64 + (stay * 1000L);
while (Environment.TickCount64 < end && host.Step(200))
{
    if (!sent && Environment.TickCount64 >= notifyAt)
    {
        sent = true;
        _ = Post();
    }
}

return 0;
