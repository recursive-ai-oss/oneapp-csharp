using System.Security.Cryptography;
using OnePlatform;

namespace OneApp;

// The development harness: compiled into Debug builds only (see OneApp.csproj). Setting ONEAPP_HARNESS (or AppOptions.Harness) makes the
// app listen for MCP on a local socket; docs/harness.md lists the verbs.
public sealed partial class AppHost
{
    // While a listener is up the loop wakes this often to run verbs that arrived on another thread; the platform layer has no
    // cross-thread wake yet. A host without a listener sleeps as long as before.
    private const int HarnessPollMilliseconds = 20;

    private Harness.HarnessListener? _harness;
    private bool _harnessBusy;
    private bool _quitRequestedByHarness;

    /// <summary>Where the listener of a development build is, as <c>unix:PATH</c> or <c>tcp:127.0.0.1:PORT</c>; null when none is running.</summary>
    internal string? HarnessAddress => _harness?.Address;

    // ONEAPP_BACKEND=headless runs any app without a window system, so a tool can start it without touching the desktop the shell belongs to.
    static partial void OverrideBackend(ref PlatformBackendKind backend)
    {
        var name = Environment.GetEnvironmentVariable("ONEAPP_BACKEND");
        if (!string.IsNullOrEmpty(name) && Enum.TryParse<PlatformBackendKind>(name, ignoreCase: true, out var kind) && Enum.IsDefined(kind))
        {
            backend = kind;
        }
    }

    partial void AttachHarness(AppOptions options)
    {
        var spec = options.Harness ?? Environment.GetEnvironmentVariable("ONEAPP_HARNESS");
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
        _harness = new Harness.HarnessListener(verbs.All, Harness.Verbs.Instructions, token);
        try
        {
            _harness.Start(spec, Environment.GetEnvironmentVariable("ONEAPP_HARNESS_INFO"));
        }
        catch
        {
            _harness.Dispose();
            _harness = null;
            throw;
        }
    }

    partial void LimitHarnessWait(ref int waitMilliseconds)
    {
        if (_harness is not null)
        {
            waitMilliseconds = Math.Min(waitMilliseconds, HarnessPollMilliseconds);
        }
    }

    partial void PumpHarness()
    {
        // A verb may step the loop itself (waiting, settling after input); those inner steps must not run verbs again.
        if (_harness is null || _harnessBusy)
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
        if (_harness is null)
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
