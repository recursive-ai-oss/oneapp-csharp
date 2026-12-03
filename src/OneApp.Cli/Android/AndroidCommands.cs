using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli.Android;

/// <summary>The Android verbs: <c>package --format apk</c>, <c>install --android</c>, <c>uninstall --android</c> and <c>run --android</c>.</summary>
internal static class AndroidCommands
{
    /// <summary><c>oneapp package PROJECT --format apk|aab [--abi LIST] [--configuration C] [--output DIR] [--keystore FILE | --debug-key]</c>.</summary>
    internal static async Task<int> PackageAsync(CliArgs args)
    {
        var bundle = args.Option("format") == "aab";
        var result = await BuildAsync(args, deviceAbi: null, bundle: bundle).ConfigureAwait(false);
        Console.Out.WriteLine(Installer.Json(("format", bundle ? "aab" : "apk"), ("file", result.File), ("size", result.Size.ToString(CultureInfo.InvariantCulture)), ("package", result.Package),
            ("version", result.VersionName), ("versionCode", result.VersionCode.ToString(CultureInfo.InvariantCulture)), ("abis", string.Join(',', result.Abis)),
            ("debuggable", result.Debuggable ? "true" : "false"), ("signing", result.Signing), ("certificateSha256", result.CertificateSha256)));
        return 0;
    }

    /// <summary><c>oneapp install PROJECT --android [--serial S]</c>: builds for the device and installs the package; nothing else is added to the device.</summary>
    internal static async Task<int> InstallAsync(CliArgs args)
    {
        var sdk = AndroidSdk.Find(args.Option("sdk"), needNdk: false);
        var serial = args.Option("serial");
        var abi = await DeviceAbiAsync(sdk, serial).ConfigureAwait(false);
        var result = await BuildAsync(args, abi).ConfigureAwait(false);
        await AdbAsync(sdk, serial, ["install", "-r", result.File], "install_failed").ConfigureAwait(false);
        Console.Out.WriteLine(Installer.Json(("installed", result.Package), ("file", result.File), ("abi", abi), ("serial", serial)));
        return 0;
    }

    /// <summary><c>oneapp uninstall PACKAGE --android [--serial S]</c>.</summary>
    internal static async Task<int> UninstallAsync(CliArgs args)
    {
        var sdk = AndroidSdk.Find(args.Option("sdk"), needNdk: false);
        var target = args.Word(1, "package name or project");
        var package = target;
        if (File.Exists(target) || Directory.Exists(target))
        {
            package = Installer.RequireAppId(await Installer.ReadProperties(Installer.FindProject(target)).ConfigureAwait(false), target);
        }

        await AdbAsync(sdk, args.Option("serial"), ["uninstall", package], "uninstall_failed").ConfigureAwait(false);
        Console.Out.WriteLine(Installer.Json(("uninstalled", package)));
        return 0;
    }

    /// <summary>
    /// <c>oneapp run PROJECT --android [--serial S]</c>: builds a development package, installs it, starts it with the harness listening on a
    /// loopback port, forwards that port to the computer and prints where to reach it; every other <c>oneapp</c> command then finds the app.
    /// </summary>
    internal static async Task<int> RunAsync(CliArgs args)
    {
        var sdk = AndroidSdk.Find(args.Option("sdk"), needNdk: false);
        var serial = args.Option("serial");
        var abi = await DeviceAbiAsync(sdk, serial).ConfigureAwait(false);
        var result = await BuildAsync(args, abi, forceDebug: true).ConfigureAwait(false);
        await AdbAsync(sdk, serial, ["install", "-r", result.File], "install_failed").ConfigureAwait(false);
        // A run starts from a clean process, so the listener's discovery file is the new one.
        await AdbAsync(sdk, serial, ["shell", "am", "force-stop", result.Package], "stop_failed").ConfigureAwait(false);

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var devicePort = Random.Shared.Next(20000, 60000);
        var launch = new List<string> { "shell", "am", "start", "-W", "-n", result.Package + "/" + AndroidPackager.ActivityClass, "-e", "oneplatform.args", $"'--oneapp-harness tcp:{devicePort} --oneapp-token {token}{(args.Rest.Length > 0 ? " " + string.Join(' ', args.Rest) : "")}'" };
        await AdbAsync(sdk, serial, launch, "launch_failed").ConfigureAwait(false);

        // The app listens on the port it was given; the kernel's socket table on the device says when it does (a debuggable app's files are
        // not needed for that, and nothing is written to the device).
        var timeout = TimeSpan.FromSeconds(args.Int("timeout") ?? 120);
        var clock = Stopwatch.StartNew();
        var listening = false;
        var hex = ":" + devicePort.ToString("X4", CultureInfo.InvariantCulture) + " ";
        while (clock.Elapsed < timeout && !listening)
        {
            var table = await AdbAsync(sdk, serial, ["shell", "cat", "/proc/net/tcp", "/proc/net/tcp6"], "info_failed").ConfigureAwait(false);
            listening = table.Split('\n').Any(l => l.Contains(hex, StringComparison.Ordinal) && l.Contains(" 0A ", StringComparison.Ordinal));
            if (!listening)
            {
                await Task.Delay(300).ConfigureAwait(false);
            }
        }

        if (!listening)
        {
            throw new CliException("timeout", $"The app did not start listening within {timeout.TotalSeconds:0} s. Its output: adb logcat -s oneplatform, or files/oneplatform-stdout.txt in the app's data (adb shell run-as {result.Package} cat files/oneplatform-stdout.txt).", 1);
        }

        var pidText = (await AdbAsync(sdk, serial, ["shell", "pidof", result.Package], "pid_failed").ConfigureAwait(false)).Trim();
        _ = int.TryParse(pidText.Split(' ')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var devicePid);
        var port = devicePort;
        var hostPort = FreePort();
        await AdbAsync(sdk, serial, ["forward", $"tcp:{hostPort}", $"tcp:{port}"], "forward_failed").ConfigureAwait(false);

        var address = $"tcp:127.0.0.1:{hostPort.ToString(CultureInfo.InvariantCulture)}";
        // pid -1 marks an app on a device: `oneapp apps` checks that its forwarded port answers instead of looking for a local process.
        var dir = AppEndpoint.PrivateDirectory();
        Directory.CreateDirectory(dir);
        var infoFile = Path.Combine(dir, $"android-{result.Package}.json");
        await File.WriteAllTextAsync(infoFile, $"{{\"pid\":-1,\"address\":\"{address}\",\"token\":\"{token}\"}}").ConfigureAwait(false);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(infoFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("package", result.Package);
            w.WriteNumber("devicePid", devicePid);
            w.WriteString("address", address);
            w.WriteString("info", infoFile);
            if (serial is not null)
            {
                w.WriteString("serial", serial);
            }

            w.WriteEndObject();
        }

        Console.Out.WriteLine(Encoding.UTF8.GetString(ms.ToArray()));
        return 0;
    }

    private static async Task<ApkResult> BuildAsync(CliArgs args, string? deviceAbi, bool forceDebug = false, bool bundle = false)
    {
        var sdk = AndroidSdk.Find(args.Option("sdk"), needNdk: true);
        var project = Installer.FindProject(args.Word(1, "project file or folder"));
        var projectDir = Path.GetDirectoryName(project)!;
        var p = await Installer.ReadProperties(project, [.. AndroidPackager.ProjectProperties, .. SigningConfig.ProjectProperties]).ConfigureAwait(false);
        // Installing on a device is for trying the app: a development build unless --configuration says otherwise.
        var configuration = forceDebug ? "Debug" : args.Option("configuration") ?? (deviceAbi is not null ? "Debug" : "Release");
        var release = !string.Equals(configuration, "Debug", StringComparison.OrdinalIgnoreCase) && !args.Flag("debug-key");
        var config = SigningConfig.ForCommand(args, p, projectDir);
        var signing = AndroidSigning.Resolve(config, release);
        var abis = (args.Option("abi") ?? (deviceAbi ?? string.Join(',', AndroidPackager.Abis.Select(a => a.Abi)))).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var output = args.Option("output") ?? (deviceAbi is null ? Directory.GetCurrentDirectory() : Path.Combine(projectDir, "obj", "oneapp-android"));
        return await AndroidPackager.BuildAsync(project, p, configuration, abis, output, signing, sdk, m => Console.Error.WriteLine(m), bundle).ConfigureAwait(false);
    }

    private static async Task<string> DeviceAbiAsync(AndroidSdk sdk, string? serial)
    {
        var abi = (await AdbAsync(sdk, serial, ["shell", "getprop", "ro.product.cpu.abi"], "no_device").ConfigureAwait(false)).Trim();
        return Array.Exists(AndroidPackager.Abis, a => a.Abi == abi)
            ? abi
            : throw new CliException("unsupported_abi", $"The device runs '{abi}'; packages are built for {string.Join(" and ", AndroidPackager.Abis.Select(a => a.Abi))}.", 2);
    }

    private static async Task<string> AdbAsync(AndroidSdk sdk, string? serial, IEnumerable<string> arguments, string code)
    {
        var all = new List<string>();
        if (serial is not null)
        {
            all.AddRange(["-s", serial]);
        }

        all.AddRange(arguments);
        try
        {
            return await AndroidPackager.Tool(sdk.Adb, all, Directory.GetCurrentDirectory(), code).ConfigureAwait(false);
        }
        catch (CliException ex) when (ex.Message.Contains("more than one device", StringComparison.OrdinalIgnoreCase))
        {
            throw new CliException("several_devices", "More than one device or emulator is connected; choose one with --serial (adb devices lists them).", 2);
        }
        catch (CliException ex) when (ex.Message.Contains("no devices", StringComparison.OrdinalIgnoreCase))
        {
            throw new CliException("no_device", "No device or emulator is connected (adb devices). Start an emulator, or connect a phone with USB debugging on.", 3);
        }
    }

    private static int FreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }
}
