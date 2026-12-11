using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using OneApp.HotReload;

namespace OneApp;

// Hot reload of markup and styles (HotReload/HotReloader.cs). It is in the package, and the app's build turns it on or off (HotReloadSwitch,
// build/RecursiveAI.OneApp.targets); with it off nothing here is reachable and the trimmer removes it.
public sealed partial class AppHost
{
    private HotReloader? _reload;
    private string? _restoreForm;

    /// <summary>The hot reloader of a development build that has one running; null otherwise.</summary>
    internal HotReloader? Reloader => _reload;

    // A process the previous one started after a reload: the old window and single-instance claim must be gone before this one takes its turn.
    static partial void WaitForPredecessor()
    {
        if (!HotReloadSwitch.IsEnabled || !int.TryParse(Environment.GetEnvironmentVariable(HotReloader.EnvWait), NumberStyles.None, CultureInfo.InvariantCulture, out var pid))
        {
            return;
        }

        try
        {
            using var old = Process.GetProcessById(pid);
            old.WaitForExit(15_000);
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
        catch (InvalidOperationException)
        {
        }
    }

    partial void AttachHotReload()
    {
        if (!HotReloadSwitch.IsEnabled || OnePlatform.RunningOn.Phone || Environment.GetEnvironmentVariable("ONEAPP_RELOAD") == "0")
        {
            return;
        }

        var project = AppContext.GetData("OneApp.HotReload.Project") as string;
        var assembly = AppContext.GetData("OneApp.HotReload.Assembly") as string;
        if (string.IsNullOrEmpty(project) || string.IsNullOrEmpty(assembly) || !File.Exists(project))
        {
            // Run from somewhere the sources are not (a copied or published app): nothing to watch.
            return;
        }

        var previous = HotReloader.Deserialize(Environment.GetEnvironmentVariable(HotReloader.EnvPrevious));
        var slot = int.TryParse(Environment.GetEnvironmentVariable(HotReloader.EnvSlot), NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : -1;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(project)))[..12].ToLowerInvariant();
        var config = new ReloadConfig
        {
            Project = project,
            AssemblyName = assembly,
            Configuration = AppContext.GetData("OneApp.HotReload.Configuration") as string ?? "Debug",
            WorkRoot = Path.Combine(Path.GetTempPath(), "oneapp-reload-" + hash),
            Slot = slot,
            Generation = previous?.Generation ?? 0,
        };
        _restoreForm = Environment.GetEnvironmentVariable(HotReloader.EnvForm);

        // The components exist already (the first window mounted its root), so the carried state goes in before the first frame is drawn.
        if (Environment.GetEnvironmentVariable(HotReloader.EnvState) is { Length: > 0 } stateFile && _options.Root is { } root)
        {
            try
            {
                ComponentState.Restore(root, stateFile);
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
            {
                Console.Error.WriteLine("[oneapp reload] could not restore component state: " + ex.Message);
            }
        }
        _reload = new HotReloader(this, config, new DotnetBuild());
        if (previous is not null)
        {
            _reload.Inherit(previous);

            // The handover is done: the tool that started the first process no longer has to wait for this one to appear.
            if (Environment.GetEnvironmentVariable("ONEAPP_HARNESS_INFO") is { Length: > 0 } info)
            {
                try
                {
                    File.Delete(info + ".restart");
                }
                catch (IOException)
                {
                    // It only saves the tool a wait.
                }
            }
        }
    }

    // Once the new process has a first page, the text the previous one had typed goes back in.
    partial void PumpHotReload()
    {
        if (!HotReloadSwitch.IsEnabled || _restoreForm is not { } file || DefaultWindow.Page is not { } page)
        {
            return;
        }

        _restoreForm = null;
        try
        {
            FormState.Restore(page, file);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Console.Error.WriteLine("[oneapp reload] could not restore the typed text: " + ex.Message);
        }
    }

    /// <summary>Uses <paramref name="reloader"/> as this app's hot reloader (tests build one with a fake build).</summary>
    internal void UseReloader(HotReloader reloader)
    {
        _reload?.Dispose();
        _reload = reloader;
    }

    partial void DetachHotReload()
    {
        if (!HotReloadSwitch.IsEnabled)
        {
            return;
        }

        _reload?.Dispose();
        _reload = null;
    }

    static partial void WaitForPredecessor();

    partial void AttachHotReload();

    partial void PumpHotReload();

    partial void DetachHotReload();
}
