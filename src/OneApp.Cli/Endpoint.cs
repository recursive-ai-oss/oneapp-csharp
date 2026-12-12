using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli;

/// <summary>Where a running app listens, as its discovery file says.</summary>
internal sealed record AppEndpoint(int Pid, string Address, string? Token, string? InfoFile)
{
    /// <summary>The private folder the listener writes sockets and discovery files to (chosen by the same code as the app side).</summary>
    public static string PrivateDirectory() => OneApp.Harness.HarnessDirectory.Resolve();

    public static AppEndpoint ReadInfo(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var root = doc.RootElement;
        return new AppEndpoint(
            root.GetProperty("pid").GetInt32(),
            root.GetProperty("address").GetString()!,
            root.TryGetProperty("token", out var t) ? t.GetString() : null,
            file);
    }

    /// <summary>The apps that are running now: discovery files whose process is alive.</summary>
    public static List<AppEndpoint> Running()
    {
        var found = new List<AppEndpoint>();
        foreach (var file in OneApp.Harness.HarnessDirectory.Existing().Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.json")))
        {
            try
            {
                var e = ReadInfo(file);
                if (IsAlive(e.Pid) || (e.Pid < 0 && AnswersLocally(e.Address)))
                {
                    found.Add(e);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                // A file that is being written or is not ours is skipped.
            }
        }

        return found;
    }

    // An app on a device has no local process; it is running while its listener accepts a connection: the forwarded loopback port of an
    // Android device, or the port behind the USB multiplexer for an iOS device.
    private static bool AnswersLocally(string address)
    {
        var parts = address.Split(':');
        try
        {
            if (parts.Length == 3 && parts[0] == "usbmux" && int.TryParse(parts[2], out var devicePort))
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                using var device = Ios.UsbMux.ConnectAsync(parts[1], devicePort, cts.Token).GetAwaiter().GetResult();
                return true;
            }

            if (parts.Length != 3 || !int.TryParse(parts[2], out var port))
            {
                return false;
            }

            using var client = new System.Net.Sockets.TcpClient();
            return client.ConnectAsync(System.Net.IPAddress.Loopback, port).Wait(500) && client.Connected;
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or AggregateException or CliException or IOException or OperationCanceledException)
        {
            return false;
        }
    }

    private static bool IsAlive(int pid)
    {
        if (pid <= 0)
        {
            return false;
        }

        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Resolves <c>--app</c>: a discovery file, an address, or (when null) the environment, then the only running app.</summary>
    public static AppEndpoint Resolve(string? app)
    {
        app ??= Environment.GetEnvironmentVariable("ONEAPP_HARNESS_INFO");
        if (app is not null)
        {
            if (app.StartsWith("unix:", StringComparison.Ordinal) || app.StartsWith("tcp:", StringComparison.Ordinal) || app.StartsWith("usbmux:", StringComparison.Ordinal))
            {
                return new AppEndpoint(0, app, Environment.GetEnvironmentVariable("ONEAPP_HARNESS_TOKEN"), null);
            }

            if (!File.Exists(app))
            {
                throw new CliException("no_app", $"'{app}' is neither a discovery file nor a unix:/tcp: address.");
            }

            return ReadInfo(app);
        }

        var running = Running();
        return running.Count switch
        {
            1 => running[0],
            0 => throw new CliException("no_app", "No OneApp app with a listener is running. Start one with 'oneapp run <project>'."),
            _ => throw new CliException("ambiguous_app", "Several apps are running (" + string.Join(", ", running.Select(r => r.Pid)) + "); pass --app with one's info file: " + string.Join(", ", running.Select(r => r.InfoFile))),
        };
    }

    /// <summary>Opens the connection and, for TCP, sends the token line that must come first.</summary>
    public async Task<Stream> ConnectAsync(CancellationToken cancellationToken)
    {
        if (Address.StartsWith("usbmux:", StringComparison.Ordinal))
        {
            // usbmux:UDID:PORT, the loopback listener of an app on a USB-connected device.
            var parts = Address.Split(':');
            if (parts.Length != 3 || !int.TryParse(parts[2], out var devicePort) || devicePort is < 1 or > 65535)
            {
                throw new CliException("bad_address", $"'{Address}' is not usbmux:UDID:PORT.");
            }

            var device = await Ios.UsbMux.ConnectAsync(parts[1], devicePort, cancellationToken).ConfigureAwait(false);
            if (Token is not null)
            {
                await device.WriteAsync(Encoding.UTF8.GetBytes(Token + "\n"), cancellationToken).ConfigureAwait(false);
            }

            return device;
        }

        Socket socket;
        try
        {
            if (Address.StartsWith("unix:", StringComparison.Ordinal))
            {
                UnixDomainSocketEndPoint target;
                try
                {
                    target = new UnixDomainSocketEndPoint(Address[5..]);
                }
                catch (ArgumentException)
                {
                    // sun_path is a fixed-size field (104 bytes on macOS, 108 on Linux): a longer path names no socket that could exist.
                    throw new CliException("bad_address", $"'{Address}' is empty or too long for a Unix socket address; use the app's info file with --app, or a shorter path.", 2);
                }

                socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                await socket.ConnectAsync(target, cancellationToken).ConfigureAwait(false);
            }
            else if (Address.StartsWith("tcp:", StringComparison.Ordinal))
            {
                var parts = Address.Split(':');
                if (parts.Length != 3 || !IPAddress.TryParse(parts[1], out var ip) || !IPAddress.IsLoopback(ip) || !int.TryParse(parts[2], out var port))
                {
                    throw new CliException("bad_address", $"'{Address}' is not tcp:127.0.0.1:PORT (only loopback is allowed).");
                }

                socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(new IPEndPoint(ip, port), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                throw new CliException("bad_address", $"'{Address}' is not unix:PATH, tcp:127.0.0.1:PORT or usbmux:UDID:PORT.");
            }
        }
        catch (SocketException ex)
        {
            throw new CliException("connect_failed", $"Cannot connect to {Address}: {ex.Message}. Is the app still running?");
        }

        var stream = new NetworkStream(socket, ownsSocket: true);
        if (Token is not null)
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(Token + "\n"), cancellationToken).ConfigureAwait(false);
        }

        return stream;
    }
}

/// <summary>A failure the tool reports as JSON with a stable code, then exits.</summary>
internal sealed class CliException(string code, string message, int exitCode = 3) : Exception(message)
{
    public string Code { get; } = code;

    public int ExitCode { get; } = exitCode;
}
