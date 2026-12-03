using System.Security.Cryptography;
using OnePlatform;

namespace OneApp;

// The development harness: it is in the package, and the app's build turns it on or off (HarnessSwitch, build/RecursiveAI.OneApp.targets);
// with it off nothing here is reachable and the trimmer removes it. Setting ONEAPP_HARNESS (or AppOptions.Harness) makes the
// app listen for MCP on a local socket; docs/harness.md lists the verbs.
public sealed partial class AppHost
{
    private Harness.HarnessListener? _harness;
    private bool _harnessBusy;
    private bool _quitRequestedByHarness;

    /// <summary>Where the listener of a development build is, as <c>unix:PATH</c> or <c>tcp:127.0.0.1:PORT</c>; null when none is running.</summary>
    internal string? HarnessAddress => _harness?.Address;

    // ONEAPP_BACKEND=headless runs any app without a window system, so a tool can start it without touching the desktop the shell belongs to.
    static partial void OverrideBackend(ref PlatformBackendKind backend)
    {
        if (!Harness.HarnessSwitch.IsEnabled)
        {
            return;
        }

        var name = Environment.GetEnvironmentVariable("ONEAPP_BACKEND");
        if (!string.IsNullOrEmpty(name) && Enum.TryParse<PlatformBackendKind>(name, ignoreCase: true, out var kind) && Enum.IsDefined(kind))
        {
            backend = kind;
        }
    }

    partial void AttachHarness(AppOptions options)
    {
        if (!Harness.HarnessSwitch.IsEnabled)
        {
            return;
        }

        var spec = options.Harness ?? Environment.GetEnvironmentVariable("ONEAPP_HARNESS");
        var info = Environment.GetEnvironmentVariable("ONEAPP_HARNESS_INFO");
        if (OperatingSystem.IsIOS() && string.IsNullOrEmpty(spec))
        {
            // A phone has no shell to set variables in and no shared socket folder: a development build listens on a loopback port of its own and
            // writes where it is, with the token, to a file in the app's Documents folder for the tools to read.
            spec = "tcp:0";
        }

        if (info is null && OnePlatform.RunningOn.Android && Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } androidHome)
        {
            // An Android app has no per-user runtime folder to leave a discovery file in; the app's own files folder (HOME) is where `oneapp` looks.
            info = Path.Combine(androidHome, "oneapp-harness.json");
        }

        if (OperatingSystem.IsIOS() && string.IsNullOrEmpty(info))
        {
            info = Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? Path.GetTempPath(), "Documents", "oneapp-harness.json");
        }

        if (string.IsNullOrEmpty(spec) || spec == "0")
        {
            return;
        }

        if (spec is "1" or "auto")
        {
            spec = "unix:auto";
        }

        string? token = null;
        if (spec.StartsWith("tcp:", StringComparison.Ordinal))
        {
            token = Environment.GetEnvironmentVariable("ONEAPP_HARNESS_TOKEN");
            if (string.IsNullOrEmpty(token))
            {
                token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            }
        }

        var verbs = new Harness.Verbs(this);
        _harness = new Harness.HarnessListener(verbs.All, Harness.Verbs.Instructions, token, Wake);
        try
        {
            _harness.Start(spec, info);
        }
        catch
        {
            _harness.Dispose();
            _harness = null;
            throw;
        }
    }

    partial void PumpHarness()
    {
        // A verb may step the loop itself (waiting, settling after input); those inner steps must not run verbs again.
        if (!Harness.HarnessSwitch.IsEnabled || _harness is null || _harnessBusy)
        {
            return;
        }

        _harnessBusy = true;
        try
        {
            _harness.Pump();
        }
        finally
        {
            _harnessBusy = false;
        }
    }

    partial void DetachHarness()
    {
        if (!Harness.HarnessSwitch.IsEnabled || _harness is null)
        {
            return;
        }

        // The answer to a quit is written by another thread just after the verb returns; give it a moment before the socket closes.
        if (_quitRequestedByHarness)
        {
            Thread.Sleep(150);
        }

        _harness.Dispose();
        _harness = null;
    }

    internal void NoteHarnessQuit() => _quitRequestedByHarness = true;

}
