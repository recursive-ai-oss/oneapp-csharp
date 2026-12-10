using OneApp;
using OneRender.Interaction;

namespace SignInSample;

/// <summary>
/// A sign-in form for checking autofill and password managers: the system describes the fields to a password manager, fills them as typing, and
/// offers to save the credential after the form is submitted. The page handles the submission itself, as a single-page app does.
/// </summary>
public static class Program
{
    private const string Page = """
        <body style="margin:0;font:18px sans-serif;padding:24px">
          <h1 style="font-size:24px">Sign in</h1>
          <form id="login">
            <label for="user">Email</label>
            <input id="user" name="user" type="email" autocomplete="username" style="display:block;width:100%;height:44px;font-size:18px;margin:6px 0 18px">
            <label for="pass">Password</label>
            <input id="pass" name="pass" type="password" autocomplete="current-password" style="display:block;width:100%;height:44px;font-size:18px;margin:6px 0 18px">
            <button id="go" type="submit" style="height:48px;width:100%;font-size:18px">Sign in</button>
          </form>
          <p id="result" role="status">Not signed in</p>
        </body>
        """;

    /// <summary>Shows the page until the window closes. On Android and iOS the platform calls this on the app's own thread.</summary>
    public static int Main(string[] args)
    {
        var headless = args.Contains("--headless");
        using var host = AppHost.Create(new AppOptions(Page)
        {
            Title = "Sign in",
            AppId = "dev.example.signin",
            Width = 420,
            Height = 800,
            Backend = headless ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
            UseGpu = !headless,
            Setup = Wire,
            // A check by hand reads what the window took from the system and what it described to it (logcat on Android).
            Trace = "all",
        });
        host.Run();
        return 0;
    }

    private static void Wire(InteractivePage page) =>
        page.Events.AddEventListener(EventTarget.Of(page.FindElement("login")), "submit", e =>
        {
            // A single-page sign-in: the form is not sent anywhere. Only the account is shown, never the password.
            e.PreventDefault();
            page.SetTextContent(page.FindElement("result"), "Signed in as " + page.GetValue(page.FindElement("user")));
        });
}
