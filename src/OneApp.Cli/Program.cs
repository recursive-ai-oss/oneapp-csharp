using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RecursiveAI.OneModelContext;
using RecursiveAI.OneModelContext.Protocol;

namespace OneApp.Cli;

internal static class Program
{
    private const string Usage = """
        oneapp: launch a OneApp app with its development listener and drive it. Output is JSON.

          oneapp run <project|dir> [--headless] [--detach] [--tcp] [--timeout SECONDS] [-- app args]
          oneapp install <project|dir|App.AppImage> [--configuration Release|Debug] [--rid RID] [--no-aot] [--prefix DIR]
                                           publish the app and install it for the current user (Linux: desktop entry, icon, files; an .AppImage is copied to --prefix, default ~/Applications, with its entry and icon;
                                           macOS: an app bundle in --prefix, default ~/Applications, and with --dmg [--dmg-out FILE] a disk image; --identity NAME signs with a certificate instead of ad hoc, --entitlements FILE,
                                           and with notary settings (--notary-key FILE --notary-key-id ID --notary-issuer ID) notarizes and staples, --no-notarize skips it;
                                           Windows: a signed MSIX when a certificate is configured, otherwise the files in %LOCALAPPDATA%\Programs with a Start-menu shortcut and an Apps & features entry; --unpackaged forces that)
          oneapp package <project|dir> --format appimage|deb|msix|web|apk|aab [--rid linux-x64|linux-arm64|win-x64|win-arm64] [--publisher "CN=Name"] [--output DIR] [--configuration C] [--no-aot]
                                           publish the app and write a file to hand out: a .deb or an .AppImage (Linux), an .msix (Windows, or elsewhere self-contained), or with --format web a folder for any static host,
                                           signed with --cert FILE (password in ONEAPP_WINDOWS_CERT_PASSWORD), --cert-thumbprint HEX or the cloud service (--cloud-endpoint URL --cloud-account NAME --cloud-profile NAME), --timestamp-url URL;
                                           set these once in the environment or in the per-user signing file (docs/packaging.md)
                                           --format apk|aab builds an Android package or store bundle (NativeAOT for arm64-v8a and x86_64 with the NDK; --abi LIST, --keystore FILE for a release key with the password in
                                           ONEAPP_ANDROID_KEYSTORE_PASSWORD, --debug-key for a Release build signed with the per-user development key)
          oneapp run <project|dir> --android [--serial S]      build a development package, install it, start it and forward its listener to this computer
          oneapp install <project|dir> --android [--serial S]  build for the connected device or emulator and install the package, nothing else
          oneapp package <project|dir> --format ipa|simulator-app [--device ID] [--harness] [--distribution] [--ios-identity NAME|SHA1] [--ios-profile FILE] [--output DIR]
                                           iOS: publish with NativeAOT (a Mac with Xcode) and write a signed .ipa for a device, or a Simulator .app;
                                           a device build is signed with the development profile found in Xcode's folders (or --ios-profile) and the identity that profile lists
          oneapp install <project|dir> --ios [--simulator NAME|UDID | --device ID] [--no-harness]
          oneapp run <project|dir> --ios [--simulator NAME|UDID | --device ID] [--no-harness] [-- app args]
                                           iOS: build, install and launch with the development listener; prints its address and an info file for --app
          oneapp uninstall <app id|project|dir> [--prefix DIR] [--android --serial S]
          oneapp doctor [--target linux|windows|macos|android|ios|browser] [--text]
                                           what this computer has and lacks for building, NativeAOT publishing and packaging, with how to install each; exit 1 when a required piece is missing
          oneapp apps                      running apps and where they listen
          oneapp tools                     the verbs the app offers
          oneapp status                    the app's state: presenter, frames drawn, accessibility, viewport, focus
          oneapp call <verb> [json]        any verb, with its arguments as a JSON object
          oneapp query <selector> [--limit N] [--hovered]  every command that acts on a page takes --window <id|main|focused>
          oneapp click <selector> [--index N] [--button left|middle|right]      (or: click --at X,Y)
          oneapp hover <selector>          (or: hover --at X,Y) moves the pointer onto it
          oneapp tap <selector>            (or: tap --at X,Y) a finger tap: touch pointer events, then click
          oneapp swipe <selector> --dy -300 [--dx N] [--duration MS]      (or: swipe --at X,Y ...) one finger drags and lifts; the box under it scrolls, a fast lift flings
          oneapp type <text> [--into <selector>] [--clear]
          oneapp press <keys>              Tab, Enter, Shift+Tab, Ctrl+A ...
          oneapp capture [--selector S] [--source auto|window|gpu|raster] [--out FILE]
          oneapp export-pdf [--selector S] [--out FILE] [--page a4|letter] [--margin PX] [--untagged] [--no-print-styles] [--title T]
                                           the page, or one element, as a PDF with the current field values; the file is written where the app runs
          oneapp wait <selector> [--until present|absent|visible|hidden|focused|enabled|disabled] [--text T] [--contains T] [--timeout MS]
          oneapp wait --text T | --contains T | --ms N
          oneapp <verb> [--name value ...] [JSON]      every other verb the app offers ('oneapp tools' lists them with their arguments), with dashes or underscores:
                                           a11y, selection, find, wheel, resize, window-state, windows, displays, clipboard, zoom, print, drag, focus, element, layout, computed-style, fonts, page-text, component,
                                           appearance, media, route, reload, close-window, keep-above, quit, menu-bar, native-dialog, press-hotkey, notifications, opened-urls, opened-files, url-open, document-open, secret-get,
                                           lifecycle, taskbar-status, permission, autostart, power, speech, spelling, update, memory, double-click, long-press, pen, pinch, touchpad, compose, cursor, edit-menu,
                                           os-drop, os-drag-out, layout-check, gpu-simulate-loss.
                                           Each argument the verb lists is an option typed from its schema (true/false as --visible true; arrays and objects as JSON); or give one JSON object.
                                           Example: oneapp window-state --state maximized      oneapp find --query Notes      oneapp wheel --selector '#list' --dy 300
          oneapp autofill                  what the window describes to the system's autofill (password values are never shown)
          oneapp autofill-fill <text> --id N | --selector S [--index N]      deliver a fill into a described field, as the system's own fill arrives
          oneapp mcp                       a stdio MCP bridge to the running app, for tools that speak MCP

        Every command except run, apps and mcp --help takes --app <info file | unix:PATH | tcp:127.0.0.1:PORT>;
        without it the app named by ONEAPP_HARNESS_INFO, or the only running app, is used.
        Exit codes: 0 done, 1 the app reported an error, 2 bad usage (an unknown command or option, a missing value, malformed JSON: one line of JSON with an error code and message), 3 no app or connection failed.
        """;

    public static async Task<int> Main(string[] argv)
    {
        try
        {
            var args = new CliArgs(argv);
            if (args.Positional.Count == 0 || args.Flag("help"))
            {
                Console.Out.WriteLine(Usage);
                return args.Positional.Count == 0 && !args.Flag("help") ? 2 : 0;
            }

            var command = args.Positional[0];
            if (command is "run" or "install" or "uninstall" or "package" or "update-key" or "doctor" or "apps" or "mcp" && args.Unknown(OptionsOfLongCommands) is { } unknown)
            {
                throw new CliException("usage", $"Unknown option --{unknown}. 'oneapp --help' lists each command's options.", 2);
            }

            return command switch
            {
                "run" when args.Flag("ios") => await Ios.IosCommands.RunAsync(args).ConfigureAwait(false),
                "run" => await Launcher.RunAsync(args).ConfigureAwait(false),
                "install" when args.Flag("ios") => await Ios.IosCommands.InstallAsync(args).ConfigureAwait(false),
                "install" => await Installer.InstallAsync(args).ConfigureAwait(false),
                "package" => await Packaging.Packager.PackageAsync(args).ConfigureAwait(false),
                "update-key" => await Packaging.UpdatePackaging.KeyAsync(args).ConfigureAwait(false),
                "uninstall" => await Installer.UninstallAsync(args).ConfigureAwait(false),
                "doctor" => Doctor.Run(args),
                "apps" => Apps(),
                "mcp" => await Bridge(args).ConfigureAwait(false),
                _ => await Drive(command, args).ConfigureAwait(false),
            };
        }
        catch (CliException ex)
        {
            Console.Out.WriteLine(ErrorJson(ex.Code, ex.Message));
            return ex.ExitCode;
        }
        catch (JsonException ex)
        {
            Console.Out.WriteLine(ErrorJson("invalid_argument", "A JSON value was not valid: " + ex.Message.Split('\n')[0].Trim()));
            return 2;
        }
        catch (Exception ex) when (ex is ContextException or IOException or System.Net.Sockets.SocketException or TimeoutException)
        {
            // An app that has stopped (or whose forwarded port answers with nothing behind it) drops the connection during the handshake or the call.
            Console.Out.WriteLine(ErrorJson("connect_failed", $"The app did not answer: {ex.Message} Is the app still running? Start it with 'oneapp run <project>'."));
            return 3;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Whatever else goes wrong is one line of JSON with the reason, never a stack trace.
            Console.Out.WriteLine(ErrorJson("failed", ex.Message.Split('\n')[0].Trim()));
            return 1;
        }
    }

    // An option no part of the command read is a typo, or belongs to another command: say so instead of running without it.
    private static void RejectUnread(CliArgs args)
    {
        if (args.Unread() is { } name)
        {
            throw new CliException("usage", $"Unknown option --{name} for this command. 'oneapp --help' lists each command's options.", 2);
        }
    }

    private static readonly HashSet<string> OptionsOfLongCommands = new(StringComparer.Ordinal)
    {
        "abi", "android", "app", "cert", "cert-thumbprint", "cloud-account", "cloud-dlib", "cloud-endpoint", "cloud-profile", "configuration", "debug-key", "detach", "device", "distribution",
        "dmg", "dmg-out", "entitlements", "force", "format", "harness", "headless", "help", "identity", "ios", "ios-identity", "ios-profile", "keystore", "min-version", "no-aot", "no-harness",
        "no-notarize", "notary-issuer", "notary-key", "notary-key-id", "notes", "output", "pid", "prefix", "publisher", "rid", "sdk", "serial", "signtool", "simulator", "source", "target", "tcp",
        "text", "timeout", "timestamp-url", "unpackaged", "update-base", "update-key", "update-manifest", "repeat",
    };

    internal static string ErrorJson(string code, string message)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteStartObject("error");
            w.WriteString("code", code);
            w.WriteString("message", message);
            w.WriteEndObject();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static int Apps()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteStartArray("apps");
            foreach (var a in AppEndpoint.Running())
            {
                w.WriteStartObject();
                w.WriteNumber("pid", a.Pid);
                w.WriteString("address", a.Address);
                w.WriteString("info", a.InfoFile);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        Console.Out.WriteLine(Encoding.UTF8.GetString(ms.ToArray()));
        return 0;
    }

    // Copies bytes both ways between stdio and the app's socket: the app already speaks MCP over newline-delimited JSON-RPC.
    private static async Task<int> Bridge(CliArgs args)
    {
        var endpoint = AppEndpoint.Resolve(args.Option("app"));
        await using var socket = await endpoint.ConnectAsync(CancellationToken.None).ConfigureAwait(false);
        using var cts = new CancellationTokenSource();
        var up = Task.Run(async () =>
        {
            await using var stdin = Console.OpenStandardInput();
            await stdin.CopyToAsync(socket, cts.Token).ConfigureAwait(false);
        });
        var down = Task.Run(async () =>
        {
            await using var stdout = Console.OpenStandardOutput();
            var buffer = new byte[16 * 1024];
            int n;
            while ((n = await socket.ReadAsync(buffer, cts.Token).ConfigureAwait(false)) > 0)
            {
                await stdout.WriteAsync(buffer.AsMemory(0, n), cts.Token).ConfigureAwait(false);
                await stdout.FlushAsync(cts.Token).ConfigureAwait(false);
            }
        });
        await Task.WhenAny(up, down).ConfigureAwait(false);
        await cts.CancelAsync().ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> Drive(string command, CliArgs args)
    {
        var generic = Verbs.GenericVerb(command);
        var (verb, json) = generic is null ? Verbs.Translate(command, args) : (generic, "{}");
        if (command == "call")
        {
            // The caller's JSON is passed on as it is; options beside it are not part of the verb's arguments.
            args.ReadAll();
        }

        var appOption = args.Option("app");
        if (generic is null)
        {
            RejectUnread(args);
        }

        var endpoint = AppEndpoint.Resolve(appOption);

        var stream = await endpoint.ConnectAsync(CancellationToken.None).ConfigureAwait(false);
        await using var client = await ContextClient.ConnectAsync(ContextTransport.Stream(stream)).ConfigureAwait(false);
        if (generic is not null)
        {
            // The arguments are typed from the schema the app itself publishes, so a verb added to the app works here the day it exists.
            var offered = await client.ListToolsAsync().ConfigureAwait(false);
            var tool = offered.FirstOrDefault(t => t.Name == generic)
                ?? throw new CliException("usage", $"This app does not offer '{generic}'. 'oneapp tools' lists what it does.", 2);
            json = Verbs.Generic(generic, args, tool.InputSchema);
        }

        if (verb == "tools")
        {
            var tools = await client.ListToolsAsync().ConfigureAwait(false);
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms))
            {
                w.WriteStartObject();
                w.WriteStartArray("tools");
                foreach (var t in tools)
                {
                    w.WriteStartObject();
                    w.WriteString("name", t.Name);
                    w.WriteString("description", t.Description);
                    w.WritePropertyName("inputSchema");
                    t.InputSchema.WriteTo(w);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            Console.Out.WriteLine(Encoding.UTF8.GetString(ms.ToArray()));
            return 0;
        }

        // An app on a device cannot write to this computer's disk: its capture comes back in the reply and is written here.
        string? localCapture = null;
        if (verb == "capture" && endpoint.Pid < 0)
        {
            using var asked = JsonDocument.Parse(json);
            using var rewritten = new MemoryStream();
            using (var rw = new Utf8JsonWriter(rewritten))
            {
                rw.WriteStartObject();
                foreach (var prop in asked.RootElement.EnumerateObject())
                {
                    if (prop.Name == "path")
                    {
                        localCapture = prop.Value.GetString();
                    }
                    else if (prop.Name != "inline")
                    {
                        prop.WriteTo(rw);
                    }
                }

                rw.WriteBoolean("inline", true);
                rw.WriteEndObject();
            }

            json = Encoding.UTF8.GetString(rewritten.ToArray());
        }

        using var doc = JsonDocument.Parse(json);
        CallToolResult result;
        try
        {
            result = await client.CallToolAsync(verb, doc.RootElement.Clone()).ConfigureAwait(false);
        }
        catch (ProtocolException ex)
        {
            Console.Out.WriteLine(ErrorJson("verb_failed", $"The app answered '{verb}' with an error: {ex.Message}"));
            return 1;
        }
        catch (TransportException) when (verb is "quit" or "menu_bar")
        {
            // A request that ends the app (the application menu's Quit) closes the connection before any reply.
            Console.Out.WriteLine("{\"closed\":true,\"message\":\"The app closed the connection while handling the request, which a quit does.\"}");
            return 0;
        }

        foreach (var block in result.Content)
        {
            if (block is TextContent text)
            {
                Console.Out.WriteLine(text.Text);
            }
            else if (block is ImageContent image && localCapture is not null)
            {
                await File.WriteAllBytesAsync(localCapture, Convert.FromBase64String(image.Data)).ConfigureAwait(false);
            }
        }

        return result.IsError == true ? 1 : 0;
    }
}
