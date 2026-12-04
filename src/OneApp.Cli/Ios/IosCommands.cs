using System.Globalization;
using System.Text.Json;

namespace OneApp.Cli.Ios;

/// <summary>
/// <c>oneapp package --format ipa|simulator-app</c>, <c>oneapp install --ios</c> and <c>oneapp run --ios</c>: build the app for iOS, put it on a
/// Simulator or a connected device, and start it with its development listener so <c>oneapp</c> can drive it.
/// </summary>
internal static class IosCommands
{
    private const string InfoFileName = "oneapp-harness.json";

    /// <summary>Writes an <c>.ipa</c> (device, signed with a development or distribution profile) or a Simulator <c>.app</c>.</summary>
    public static async Task<int> PackageAsync(CliArgs args, string format)
    {
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var simulator = format == "simulator-app";
        var outDir = Path.GetFullPath(args.Option("output") ?? Path.Combine(Path.GetDirectoryName(project)!, "dist"));
        Directory.CreateDirectory(outDir);
        string? udid = null;
        if (!simulator && args.Option("device") is { } device)
        {
            udid = (await ResolveDeviceAsync(device).ConfigureAwait(false)).Udid;
        }

        var bundle = await IosBundler.BuildAsync(project, simulator, args.Flag("harness"), outDir, args, udid, args.Flag("distribution")).ConfigureAwait(false);
        var file = bundle.App;
        if (!simulator)
        {
            file = Path.ChangeExtension(bundle.App, ".ipa");
            IosBundler.WriteIpa(bundle.App, file);
            Directory.Delete(bundle.App, recursive: true);
        }

        Console.Out.WriteLine(Installer.Json(("format", format), ("file", file), ("bundleId", bundle.BundleId), ("version", bundle.Version), ("signing", bundle.Signing), ("profile", bundle.Profile?.Name), ("size", Size(file))));
        return 0;
    }

    /// <summary>Builds, installs on a Simulator (<c>--simulator NAME|UDID</c>, default the booted one) or a device (<c>--device ID</c>).</summary>
    public static async Task<int> InstallAsync(CliArgs args)
    {
        var target = await InstallCoreAsync(args, harness: args.Flag("harness") || !args.Flag("no-harness")).ConfigureAwait(false);
        Console.Out.WriteLine(Installer.Json(("bundleId", target.Bundle.BundleId), ("target", target.Kind), ("id", target.Id), ("signing", target.Bundle.Signing), ("harness", target.Harness ? "true" : "false")));
        return 0;
    }

    /// <summary>Installs and launches the app; prints where its listener is, for <c>oneapp --app FILE</c>.</summary>
    public static async Task<int> RunAsync(CliArgs args)
    {
        var target = await InstallCoreAsync(args, harness: !args.Flag("no-harness")).ConfigureAwait(false);
        var bundleId = target.Bundle.BundleId;
        var info = Path.Combine(Path.GetTempPath(), "oneapp-ios-" + bundleId + "-" + InfoFileName);
        if (File.Exists(info))
        {
            File.Delete(info);
        }

        string? container = null;
        if (target.Kind == "simulator")
        {
            await Tools.RunAsync("xcrun", ["simctl", "terminate", target.Id, bundleId]).ConfigureAwait(false);
            container = (await Tools.RunCheckedAsync("container_failed", "xcrun", ["simctl", "get_app_container", target.Id, bundleId, "data"]).ConfigureAwait(false)).Trim();
            var stale = Path.Combine(container, "Documents", InfoFileName);
            if (File.Exists(stale))
            {
                File.Delete(stale);
            }

            var launch = new List<string> { "simctl", "launch", target.Id, bundleId };
            launch.AddRange(args.Rest);
            var launched = (await Tools.RunCheckedAsync("launch_failed", "xcrun", launch).ConfigureAwait(false)).Trim();
            var pid = launched.Contains(": ", StringComparison.Ordinal) ? launched[(launched.LastIndexOf(": ", StringComparison.Ordinal) + 2)..] : "";
            if (!target.Harness)
            {
                Console.Out.WriteLine(Installer.Json(("bundleId", bundleId), ("target", "simulator"), ("id", target.Id), ("pid", pid)));
                return 0;
            }

            var infoFile = Path.Combine(container, "Documents", InfoFileName);
            await WaitForAsync(() => Task.FromResult(File.Exists(infoFile) && new FileInfo(infoFile).Length > 0), args.Int("timeout") ?? 30, "The app did not write its listener file in 30 seconds; it may have crashed on launch (xcrun simctl spawn " + target.Id + " log show --last 1m).").ConfigureAwait(false);
            File.Copy(infoFile, info, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(info, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(info));
            Console.Out.WriteLine(Installer.Json(("bundleId", bundleId), ("target", "simulator"), ("id", target.Id), ("pid", pid), ("address", doc.RootElement.GetProperty("address").GetString()), ("info", info)));
            return 0;
        }

        var devArgs = DeviceLaunchArguments(target.Id, bundleId, args.Rest);
        var output = await Tools.RunCheckedAsync("launch_failed", "xcrun", devArgs).ConfigureAwait(false);
        if (!target.Harness)
        {
            Console.Out.WriteLine(Installer.Json(("bundleId", bundleId), ("target", "device"), ("id", target.Id)));
            return 0;
        }

        await WaitForAsync(() => CopyFromDeviceAsync(target.Id, bundleId, "Documents/" + InfoFileName, info), args.Int("timeout") ?? 30, "The app did not write its listener file in 30 seconds. " + output.Trim()).ConfigureAwait(false);
        // The listener is on the device's loopback: the tool reaches it over USB through the multiplexer, so the address it records says so.
        string address;
        string? token;
        using (var d = JsonDocument.Parse(File.ReadAllText(info)))
        {
            var local = d.RootElement.GetProperty("address").GetString() ?? "";
            var port = local[(local.LastIndexOf(':') + 1)..];
            address = $"usbmux:{target.Udid}:{port}";
            token = d.RootElement.TryGetProperty("token", out var t) ? t.GetString() : null;
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms))
            {
                w.WriteStartObject();
                // -1 marks an app on a device, as for Android: its process id means nothing on this computer, and verbs that copy a file
                // (capture) bring it back here instead of leaving it on the device.
                w.WriteNumber("pid", -1);
                w.WriteString("address", address);
                if (token is not null)
                {
                    w.WriteString("token", token);
                }

                w.WriteEndObject();
            }

            File.WriteAllBytes(info, ms.ToArray());
        }

        Console.Out.WriteLine(Installer.Json(("bundleId", bundleId), ("target", "device"), ("id", target.Id), ("address", address), ("info", info)));
        return 0;
    }

    private sealed record Installed(IosBundle Bundle, string Kind, string Id, bool Harness, string Udid = "");

    private static async Task<Installed> InstallCoreAsync(CliArgs args, bool harness)
    {
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var work = Path.Combine(Path.GetTempPath(), "oneapp-ios-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            if (args.Option("device") is { } deviceName)
            {
                var device = await ResolveDeviceAsync(deviceName).ConfigureAwait(false);
                var bundle = await IosBundler.BuildAsync(project, simulator: false, harness, work, args, device.Udid, args.Flag("distribution")).ConfigureAwait(false);
                await Tools.RunCheckedAsync("install_failed", "xcrun", ["devicectl", "device", "install", "app", "--device", device.Identifier, bundle.App]).ConfigureAwait(false);
                return new Installed(bundle, "device", device.Identifier, harness, device.Udid);
            }

            var sim = await ResolveSimulatorAsync(args.Option("simulator")).ConfigureAwait(false);
            if (sim.State != "Booted")
            {
                await Tools.RunCheckedAsync("boot_failed", "xcrun", ["simctl", "boot", sim.Udid]).ConfigureAwait(false);
                await Tools.RunCheckedAsync("boot_failed", "xcrun", ["simctl", "bootstatus", sim.Udid, "-b"]).ConfigureAwait(false);
            }

            var built = await IosBundler.BuildAsync(project, simulator: true, harness, work, args, null, false).ConfigureAwait(false);
            await Tools.RunCheckedAsync("install_failed", "xcrun", ["simctl", "install", sim.Udid, built.App]).ConfigureAwait(false);
            return new Installed(built, "simulator", sim.Udid, harness);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    internal sealed record Simulator(string Udid, string Name, string State, string Runtime);

    internal sealed record Device(string Identifier, string Udid, string Name);

    /// <summary>The Simulator named (by name or UDID), else the booted one, else the first available iPhone; throws when none exists.</summary>
    internal static async Task<Simulator> ResolveSimulatorAsync(string? asked)
    {
        var json = await Tools.RunCheckedAsync("simctl_failed", "xcrun", ["simctl", "list", "devices", "available", "-j"]).ConfigureAwait(false);
        var all = ParseSimulators(json);
        if (asked is not null)
        {
            return all.FirstOrDefault(s => s.Udid.Equals(asked, StringComparison.OrdinalIgnoreCase) || s.Name.Equals(asked, StringComparison.OrdinalIgnoreCase))
                ?? throw new CliException("no_simulator", $"No available Simulator is named or numbered '{asked}'. Available: " + string.Join(", ", all.Select(s => s.Name)) + ".", 2);
        }

        return all.FirstOrDefault(s => s.State == "Booted") ?? all.FirstOrDefault(s => s.Name.StartsWith("iPhone", StringComparison.Ordinal))
            ?? throw new CliException("no_simulator", "No iPhone Simulator is installed. Run: xcodebuild -downloadPlatform iOS", 2);
    }

    internal static List<Simulator> ParseSimulators(string json)
    {
        var result = new List<Simulator>();
        using var doc = JsonDocument.Parse(json);
        foreach (var runtime in doc.RootElement.GetProperty("devices").EnumerateObject())
        {
            if (!runtime.Name.Contains("iOS", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var d in runtime.Value.EnumerateArray())
            {
                result.Add(new Simulator(d.GetProperty("udid").GetString()!, d.GetProperty("name").GetString()!, d.GetProperty("state").GetString()!, runtime.Name));
            }
        }

        return result;
    }

    /// <summary>The connected device named by its identifier, UDID or name.</summary>
    internal static async Task<Device> ResolveDeviceAsync(string asked)
    {
        var file = Path.Combine(Path.GetTempPath(), "oneapp-devices-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await Tools.RunCheckedAsync("devicectl_failed", "xcrun", ["devicectl", "list", "devices", "--json-output", file]).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var found = new List<Device>();
            foreach (var d in doc.RootElement.GetProperty("result").GetProperty("devices").EnumerateArray())
            {
                var hardware = d.GetProperty("hardwareProperties");
                if (hardware.TryGetProperty("reality", out var reality) && reality.GetString() == "virtual")
                {
                    continue;
                }

                found.Add(new Device(d.GetProperty("identifier").GetString()!, hardware.TryGetProperty("udid", out var u) ? u.GetString()! : "", d.GetProperty("deviceProperties").GetProperty("name").GetString()!));
            }

            return found.FirstOrDefault(x => x.Identifier.Equals(asked, StringComparison.OrdinalIgnoreCase) || x.Udid.Equals(asked, StringComparison.OrdinalIgnoreCase) || x.Name.Equals(asked, StringComparison.OrdinalIgnoreCase))
                ?? throw new CliException("no_device", $"No connected device is named or numbered '{asked}'. Connected: " + (found.Count == 0 ? "none" : string.Join(", ", found.Select(x => x.Name))) + " (xcrun devicectl list devices).", 2);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static async Task<bool> CopyFromDeviceAsync(string device, string bundleId, string source, string destination)
    {
        var (code, _, _) = await Tools.RunAsync("xcrun", ["devicectl", "device", "copy", "from", "--device", device, "--domain-type", "appDataContainer", "--domain-identifier", bundleId, "--source", source, "--destination", destination]).ConfigureAwait(false);
        return code == 0 && File.Exists(destination);
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition, int seconds, string message)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (await condition().ConfigureAwait(false))
            {
                return;
            }

            await Task.Delay(300).ConfigureAwait(false);
        }

        throw new CliException("app_not_listening", message, 1);
    }

    private static string Size(string path) =>
        (Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : new FileInfo(path).Length).ToString(CultureInfo.InvariantCulture);

    // devicectl options that take a value; every other leading "-" word is a flag.
    private static readonly HashSet<string> DeviceLaunchValueOptions = new(StringComparer.Ordinal)
    {
        "--environment-variables", "--payload-url", "--user", "--json-output", "--log-output", "--timeout", "--platform",
    };

    /// <summary>
    /// The <c>devicectl device process launch</c> command line: devicectl's own options come first (ours, then any the caller passed after
    /// <c>--</c>), and the bundle id comes last followed by the app's arguments, as the tool's usage line has them. The words after <c>--</c>
    /// that begin with devicectl options belong to devicectl; from the first word that is not one, the rest is the app's.
    /// </summary>
    internal static List<string> DeviceLaunchArguments(string deviceId, string bundleId, IReadOnlyList<string> rest)
    {
        var list = new List<string> { "devicectl", "device", "process", "launch", "--device", deviceId, "--terminate-existing" };
        var i = 0;
        while (i < rest.Count && rest[i].StartsWith('-') && rest[i].Length > 1)
        {
            var option = rest[i++];
            list.Add(option);
            if (!option.Contains('=', StringComparison.Ordinal) && DeviceLaunchValueOptions.Contains(option) && i < rest.Count)
            {
                list.Add(rest[i++]);
            }
        }

        list.Add(bundleId);
        for (; i < rest.Count; i++)
        {
            list.Add(rest[i]);
        }

        return list;
    }
}
