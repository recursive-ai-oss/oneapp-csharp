using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace OneApp.Tests;

/// <summary>
/// A stand-in Speech Dispatcher that speaks the SSIP of the protocol document: it answers commands, takes SPEAK data, numbers the messages and sends
/// BEGIN, one INDEX_MARK per mark and END, so the speech API is tested without a daemon or a sound device. With <see cref="Hold"/> set a message
/// never ends by itself, so a test can cancel it midway.
/// </summary>
internal sealed class FakeSpeechd : IDisposable
{
    // A socket path holds at most 108 bytes, which a long temporary folder would exceed.
    private readonly string _folder = Path.Combine("/tmp", "speechd-fake-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Socket _listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
    private readonly object _lock = new();
    private readonly List<int> _held = [];
    private Socket? _client;
    private int _nextId = 1;

    public FakeSpeechd()
    {
        Directory.CreateDirectory(_folder);
        Address = "unix_socket:" + Path.Combine(_folder, "speechd.sock");
        _listener.Bind(new UnixDomainSocketEndPoint(Path.Combine(_folder, "speechd.sock")));
        _listener.Listen(1);
        new Thread(Serve) { IsBackground = true }.Start();
    }

    /// <summary>The value for <c>SPEECHD_ADDRESS</c>.</summary>
    public string Address { get; }

    public bool Hold { get; set; }

    private void Send(string s)
    {
        try
        {
            _client?.Send(Encoding.UTF8.GetBytes(s));
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
        }
    }

    private void Serve()
    {
        try
        {
            _client = _listener.Accept();
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            return;
        }

        var buf = new byte[4096];
        var pending = new StringBuilder();
        var inData = false;
        var data = new StringBuilder();
        try
        {
            while (true)
            {
                var n = _client.Receive(buf);
                if (n == 0)
                {
                    return;
                }

                pending.Append(Encoding.UTF8.GetString(buf, 0, n));
                int nl;
                while ((nl = pending.ToString().IndexOf("\r\n", StringComparison.Ordinal)) >= 0)
                {
                    var line = pending.ToString(0, nl);
                    pending.Remove(0, nl + 2);
                    if (inData)
                    {
                        if (line == ".")
                        {
                            inData = false;
                            Queue(data.ToString().TrimEnd('\n'));
                            data.Clear();
                        }
                        else
                        {
                            data.Append(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line).Append('\n');
                        }

                        continue;
                    }

                    var upper = line.ToUpperInvariant();
                    if (upper == "SPEAK")
                    {
                        inData = true;
                        Send("230 OK RECEIVING DATA\r\n");
                    }
                    else if (upper == "LIST SYNTHESIS_VOICES")
                    {
                        Send("249-English (Great Britain)\ten-GB\tnone\r\n249-German\tde\tnone\r\n249 OK VOICE LIST SENT\r\n");
                    }
                    else if (upper == "CANCEL SELF")
                    {
                        List<int> take;
                        lock (_lock)
                        {
                            take = [.. _held];
                            _held.Clear();
                        }

                        Send("210 OK CANCELED\r\n");
                        foreach (var id in take)
                        {
                            Send($"703-{id}\r\n703-1\r\n703 CANCELED\r\n");
                        }
                    }
                    else if (upper == "QUIT")
                    {
                        Send("231 HAPPY HACKING\r\n");
                        return;
                    }
                    else if (upper.StartsWith("SET ", StringComparison.Ordinal) || upper is "PAUSE SELF" or "RESUME SELF")
                    {
                        Send("209 OK\r\n");
                    }
                    else
                    {
                        Send("500 ERROR UNKNOWN COMMAND\r\n");
                    }
                }
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
        }
    }

    private void Queue(string ssml)
    {
        int id;
        lock (_lock)
        {
            id = _nextId++;
            if (Hold)
            {
                _held.Add(id);
            }
        }

        Send($"225-{id}\r\n225 OK MESSAGE QUEUED\r\n");
        var sb = new StringBuilder($"701-{id}\r\n701-1\r\n701 BEGIN\r\n");
        foreach (Match m in Regex.Matches(ssml, "<mark name=\"([^\"]*)\"/>"))
        {
            sb.Append($"700-{id}\r\n700-1\r\n700-{m.Groups[1].Value}\r\n700 INDEX_MARK\r\n");
        }

        if (!Hold)
        {
            sb.Append($"702-{id}\r\n702-1\r\n702 END\r\n");
        }

        Send(sb.ToString());
    }

    public void Dispose()
    {
        _client?.Dispose();
        _listener.Dispose();
        try
        {
            Directory.Delete(_folder, true);
        }
        catch (IOException)
        {
        }
    }
}
