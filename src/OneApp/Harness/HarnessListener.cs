using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RecursiveAI.OneModelContext;
using RecursiveAI.OneModelContext.JsonRpc;
using RecursiveAI.OneModelContext.Protocol;

namespace OneApp.Harness;

/// <summary>One verb: its MCP tool definition and what it does. <see cref="Run"/> is called on the UI thread.</summary>
internal sealed record Verb(string Name, string Description, string InputSchema, bool ChangesState, Func<HarnessArgs, VerbResult> Run)
{
    private HashSet<string>? _allowed;

    public HashSet<string> AllowedArguments
    {
        get
        {
            if (_allowed is null)
            {
                using var doc = JsonDocument.Parse(InputSchema);
                _allowed = [];
                foreach (var p in doc.RootElement.GetProperty("properties").EnumerateObject())
                {
                    _allowed.Add(p.Name);
                }
            }

            return _allowed;
        }
    }
}

/// <summary>
/// The listener of a development build: a local socket that speaks MCP (newline-delimited JSON-RPC, the protocol's stdio framing) with one
/// tool per verb. Connections are read on background threads; every verb runs on the thread that calls <see cref="Pump"/>, the app's UI
/// thread, so the page never sees a second thread.
/// </summary>
internal sealed class HarnessListener : IDisposable
{
    /// <summary>The longest request line accepted, in bytes.</summary>
    public const int MaxLineBytes = 1024 * 1024;

    private const int TokenLineMaxBytes = 256;
    private const int HandshakeSeconds = 5;

    private readonly Dictionary<string, Verb> _verbs;
    private readonly ContextServer _server;
    private readonly ConcurrentQueue<Pending> _queue = new();
    private readonly List<Socket> _clients = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly byte[]? _token;
    private readonly object _replyLock = new();
    private long _linesWritten;
    private long _linesOwed;
    private readonly Action? _wake;
    private Socket? _listener;
    private Thread? _acceptor;
    private string? _socketPath;
    private string? _infoPath;

    // The version of the OneApp assembly the listener is part of (major.minor.patch), which is what a client wants to know about the server.
    private static string Version { get; } = typeof(HarnessListener).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public HarnessListener(IReadOnlyList<Verb> verbs, string instructions, string? token, Action? wake = null)
    {
        _wake = wake;
        _token = token is null ? null : Encoding.UTF8.GetBytes(token);
        _verbs = verbs.ToDictionary(v => v.Name, StringComparer.Ordinal);
        var options = new ContextServerOptions { ReaderOptions = new JsonRpcReaderOptions { MaxMessageBytes = MaxLineBytes } };
        _server = new ContextServer("oneapp", Version, options) { Instructions = instructions };
        foreach (var verb in verbs)
        {
            var schema = JsonDocument.Parse(verb.InputSchema).RootElement.Clone();
            var definition = new ToolDefinition(verb.Name, verb.Description, schema) { Annotations = new ToolAnnotations { ReadOnlyHint = !verb.ChangesState } };
            var name = verb.Name;
            _server.Tools.Add(definition, (arguments, _) => CallAsync(name, arguments));
        }
    }

    /// <summary>What a client dials: <c>unix:PATH</c> or <c>tcp:127.0.0.1:PORT</c>.</summary>
    public string? Address { get; private set; }

    /// <summary>The token a TCP client sends as its first line; null for a Unix socket.</summary>
    public string? Token => _token is null ? null : Encoding.UTF8.GetString(_token);

    /// <summary>The private folder for sockets and discovery files: <c>oneapp-harness-USER</c>, mode 0700, in a place where a socket path fits (see <c>docs/harness.md</c>).</summary>
    public static string PrivateDirectory() => HarnessDirectory.Resolve();

    /// <summary>Starts listening. <paramref name="spec"/> is <c>unix:PATH</c>, <c>unix:auto</c> or <c>tcp:PORT</c> (loopback, port 0 picks one).</summary>
    public void Start(string spec, string? infoPath)
    {
        if (spec.StartsWith("tcp:", StringComparison.Ordinal))
        {
            StartTcp(spec);
        }
        else if (spec.StartsWith("unix:", StringComparison.Ordinal))
        {
            StartUnix(spec[5..]);
        }
        else
        {
            throw new IOException($"'{spec}' is not unix:PATH, unix:auto or tcp:PORT.");
        }

        _acceptor = new Thread(AcceptLoop) { IsBackground = true, Name = "oneapp-harness-accept" };
        _acceptor.Start();
        WriteInfo(infoPath);
    }

    // A process that runs several hosts (a test run, an app with a second AppHost) must give each its own socket: the same name would hand the second host's
    // clients to the first, and closing either would delete the file the other listens on. The first is "<pid>.sock", as tools look for it; later ones are numbered.
    private static readonly HashSet<string> s_autoPaths = [];

    private string? _autoPath;

    private string ClaimAutoPath()
    {
        var pid = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        lock (s_autoPaths)
        {
            for (var n = 1; ; n++)
            {
                var name = n == 1 ? pid + ".sock" : pid + "-" + n.ToString(CultureInfo.InvariantCulture) + ".sock";
                var path = Path.Combine(PrivateDirectory(), name);
                if (s_autoPaths.Add(path))
                {
                    _autoPath = path;
                    return path;
                }
            }
        }
    }

    private void StartUnix(string path)
    {
        if (path == "auto" || path.Length == 0)
        {
            path = ClaimAutoPath();
        }

        _socketPath = Path.GetFullPath(path);
        HarnessDirectory.CheckSocketPath(_socketPath);
        if (File.Exists(_socketPath))
        {
            File.Delete(_socketPath);
        }

        try
        {
            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(new UnixDomainSocketEndPoint(_socketPath));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(_socketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            _listener.Listen(8);
        }
        catch (SocketException ex)
        {
            throw new IOException($"Cannot listen on {_socketPath}: {ex.Message}", ex);
        }

        Address = "unix:" + _socketPath;
    }

    private void StartTcp(string spec)
    {
        if (!int.TryParse(spec.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port > 65535)
        {
            throw new IOException($"'{spec}' is not tcp:PORT (0 to 65535).");
        }

        if (_token is null)
        {
            throw new InvalidOperationException("A TCP listener needs a token.");
        }

        try
        {
            // Loopback only: nothing off this machine can reach the listener, and the token keeps other local users out.
            _listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            _listener.Bind(new IPEndPoint(IPAddress.Loopback, port));
            _listener.Listen(8);
        }
        catch (SocketException ex)
        {
            throw new IOException($"Cannot listen on {spec}: {ex.Message}", ex);
        }

        Address = "tcp:127.0.0.1:" + ((IPEndPoint)_listener.LocalEndPoint!).Port.ToString(CultureInfo.InvariantCulture);
    }

    // Tells a launcher or tool where to dial: the address, the token, the process id. The file is readable by this user only.
    private void WriteInfo(string? infoPath)
    {
        infoPath ??= Path.Combine(PrivateDirectory(), Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".json");
        using var o = new JsonOut();
        var w = o.Writer;
        w.WriteStartObject();
        w.WriteNumber("pid", Environment.ProcessId);
        w.WriteString("address", Address);
        if (Token is not null)
        {
            w.WriteString("token", Token);
        }

        w.WriteEndObject();
        var text = o.Finish();
        var temp = infoPath + ".tmp";
        File.WriteAllText(temp, text);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temp, infoPath, overwrite: true);
        _infoPath = infoPath;
    }

    private void AcceptLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            Socket client;
            try
            {
                // Blocks until a client connects. Dispose cancels _stop, which ends the wait; nothing polls, so an idle listener costs no wake-ups.
                client = _listener!.AcceptAsync(_stop.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or OperationCanceledException)
            {
                return;
            }

            lock (_clients)
            {
                _clients.Add(client);
            }

            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(Socket client)
    {
        try
        {
            await using var stream = new CountingStream(new NetworkStream(client, ownsSocket: false), CountLines);
            if (_token is not null && !await CheckTokenAsync(stream).ConfigureAwait(false))
            {
                return;
            }

            await _server.RunAsync(ContextTransport.Stream(stream, MaxLineBytes), _stop.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The client went away, or the listener is stopping.
        }
        finally
        {
            lock (_clients)
            {
                _clients.Remove(client);
            }

            client.Dispose();
        }
    }

    // The first line of a TCP connection is the token. Bytes are read one at a time up to a small bound and compared in constant time.
    private async Task<bool> CheckTokenAsync(Stream stream)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(HandshakeSeconds));
        var line = new byte[TokenLineMaxBytes];
        var count = 0;
        var one = new byte[1];
        try
        {
            while (count < line.Length)
            {
                if (await stream.ReadAsync(one, timeout.Token).ConfigureAwait(false) == 0)
                {
                    return false;
                }

                if (one[0] == (byte)'\n')
                {
                    break;
                }

                line[count++] = one[0];
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        if (count > 0 && line[count - 1] == (byte)'\r')
        {
            count--;
        }

        return count == _token!.Length && CryptographicOperations.FixedTimeEquals(line.AsSpan(0, count), _token);
    }

    private ValueTask<CallToolResult> CallAsync(string name, JsonElement arguments)
    {
        var request = new Pending(_verbs[name], arguments.ValueKind == JsonValueKind.Object ? arguments.Clone() : default);
        _queue.Enqueue(request);
        // The app loop sleeps in the operating system; this ends the sleep so the verb runs now.
        _wake?.Invoke();
        return new ValueTask<CallToolResult>(request.Done.Task);
    }

    /// <summary>Runs the verbs that have arrived, on the calling thread. Returns how many ran.</summary>
    public int Pump()
    {
        var count = 0;
        while (_queue.TryDequeue(out var request))
        {
            var result = Execute(request);
            lock (_replyLock)
            {
                // The reply is one line, written by a connection thread after this returns. Note which line it will be, so a quit can wait for it.
                _linesOwed = Math.Max(_linesOwed, _linesWritten) + 1;
            }

            request.Done.SetResult(result);
            count++;
        }

        return count;
    }

    private void CountLines(long lines)
    {
        lock (_replyLock)
        {
            _linesWritten += lines;
        }
    }

    /// <summary>
    /// Waits, up to <paramref name="timeout"/>, until the replies to the verbs that have run are written to their connections. Call it before
    /// <see cref="Dispose"/> when the app is quitting: a verb whose effect ends the app (a click on a Quit button) would otherwise lose its
    /// reply to the socket closing. Returns at once when no client is connected.
    /// </summary>
    public void DrainReplies(TimeSpan timeout)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            lock (_replyLock)
            {
                if (_linesWritten >= _linesOwed)
                {
                    return;
                }
            }

            lock (_clients)
            {
                if (_clients.Count == 0)
                {
                    return;
                }
            }

            Thread.Sleep(1);
        }
    }

    private static CallToolResult Execute(Pending request)
    {
        try
        {
            var args = new HarnessArgs(request.Verb.Name, request.Arguments, request.Verb.AllowedArguments);
            var result = request.Verb.Run(args);
            List<ContentBlock> content = [TextContent.Of(result.Json)];
            if (result.Png is { Length: > 0 } png)
            {
                // The server drops an image over its inline limit and says so in a text block.
                content.Add(new ImageContent { Data = Convert.ToBase64String(png), MimeType = "image/png" });
            }

            return new CallToolResult { Content = content };
        }
        catch (HarnessException ex)
        {
            return Failure(ex.Code, ex.Message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A bug in a verb or in the app's own code it ran: the caller needs to read what broke, and the app goes on.
            return Failure("internal_error", ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static CallToolResult Failure(string code, string message)
    {
        using var o = new JsonOut();
        o.Writer.WriteStartObject();
        o.Writer.WriteStartObject("error");
        o.Writer.WriteString("code", code);
        o.Writer.WriteString("message", message);
        o.Writer.WriteEndObject();
        o.Writer.WriteEndObject();
        return new CallToolResult { IsError = true, Content = [TextContent.Of(o.Finish())] };
    }

    public void Dispose()
    {
        _stop.Cancel();
        try
        {
            _listener?.Dispose();
        }
        catch (SocketException)
        {
            // Closing a listener that is already gone is fine.
        }

        lock (_clients)
        {
            foreach (var c in _clients)
            {
                c.Dispose();
            }
        }

        while (_queue.TryDequeue(out var request))
        {
            request.Done.TrySetException(new ObjectDisposedException(nameof(HarnessListener)));
        }

        TryDelete(_socketPath);
        TryDelete(_infoPath);
        if (_autoPath is not null)
        {
            lock (s_autoPaths)
            {
                s_autoPaths.Remove(_autoPath);
            }
        }
    }

    private static void TryDelete(string? path)
    {
        try
        {
            if (path is not null)
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // A leftover file only misleads discovery; the next run replaces it.
        }
    }

    // Counts the lines written, so the host can tell when the replies it queued have left the process.
    private sealed class CountingStream(Stream inner, Action<long> onLines) : Stream
    {
        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => false;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => inner.Read(buffer);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            onLines(buffer.Count((byte)'\n'));
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            onLines(buffer.Span.Count((byte)'\n'));
        }
    }

    private sealed class Pending(Verb verb, JsonElement arguments)
    {
        public Verb Verb { get; } = verb;

        public JsonElement Arguments { get; } = arguments;

        public TaskCompletionSource<CallToolResult> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
