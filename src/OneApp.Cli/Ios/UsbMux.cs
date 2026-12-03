using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;

namespace OneApp.Cli.Ios;

/// <summary>
/// A client for macOS's USB multiplexer, the service behind <c>/var/run/usbmuxd</c> that Apple's own tools use to talk to a connected
/// iPhone or iPad. A request is a length-prefixed property list; a <c>Connect</c> turns the socket into a plain byte stream to a TCP
/// port on the device, so a listener the app keeps on the device's loopback address is reachable from the computer without being exposed on any network.
/// </summary>
/// <remarks>Packet layout (all little-endian 32-bit): total length, protocol version 1, message type 8 (property list), tag, then the XML property list.</remarks>
internal static class UsbMux
{
    /// <summary>Where the multiplexer listens.</summary>
    internal const string SocketPath = "/var/run/usbmuxd";

    private const int MaxPacketBytes = 1024 * 1024;

    /// <summary>Builds one request packet.</summary>
    internal static byte[] Packet(uint tag, string plistXml)
    {
        var body = Encoding.UTF8.GetBytes(plistXml);
        var packet = new byte[16 + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(0), (uint)packet.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(8), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(12), tag);
        body.CopyTo(packet.AsSpan(16));
        return packet;
    }

    /// <summary>The <c>Connect</c> request: the port goes in network byte order, as the service expects.</summary>
    internal static string ConnectRequest(int deviceId, int port)
    {
        var swapped = (ushort)(((port & 0xFF) << 8) | ((port >> 8) & 0xFF));
        return Plist("<key>MessageType</key><string>Connect</string><key>ClientVersionString</key><string>oneapp</string><key>ProgName</key><string>oneapp</string>"
            + $"<key>DeviceID</key><integer>{deviceId}</integer><key>PortNumber</key><integer>{swapped}</integer><key>kLibUSBMuxVersion</key><integer>3</integer>");
    }

    internal static string ListRequest() =>
        Plist("<key>MessageType</key><string>ListDevices</string><key>ClientVersionString</key><string>oneapp</string><key>ProgName</key><string>oneapp</string><key>kLibUSBMuxVersion</key><integer>3</integer>");

    private static string Plist(string dictBody) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n<plist version=\"1.0\"><dict>" + dictBody + "</dict></plist>\n";

    /// <summary>Reads one reply packet's property list, with bounds checks on the length the peer announces.</summary>
    internal static async Task<XElement> ReadReplyAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[16];
        await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length < 16 || length > MaxPacketBytes)
        {
            throw new CliException("usbmux_protocol", $"The USB multiplexer sent a packet of {length} bytes, which is not a valid reply.", 3);
        }

        var body = new byte[length - 16];
        await stream.ReadExactlyAsync(body, cancellationToken).ConfigureAwait(false);
        try
        {
            var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null };
            using var reader = System.Xml.XmlReader.Create(new MemoryStream(body), settings);
            return XDocument.Load(reader).Root?.Element("dict") ?? throw new CliException("usbmux_protocol", "The USB multiplexer's reply is not a property list.", 3);
        }
        catch (System.Xml.XmlException ex)
        {
            throw new CliException("usbmux_protocol", "The USB multiplexer's reply is not a property list: " + ex.Message, 3);
        }
    }

    /// <summary>The value after the key <paramref name="key"/> in a property list dictionary, or null.</summary>
    internal static XElement? Value(XElement dict, string key)
    {
        var nodes = dict.Elements().ToList();
        for (var i = 0; i + 1 < nodes.Count; i++)
        {
            if (nodes[i].Name == "key" && nodes[i].Value == key)
            {
                return nodes[i + 1];
            }
        }

        return null;
    }

    private static async Task<Socket> OpenAsync(CancellationToken cancellationToken)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(SocketPath), cancellationToken).ConfigureAwait(false);
            return socket;
        }
        catch (SocketException ex)
        {
            socket.Dispose();
            throw new CliException("usbmux_unavailable", $"Cannot reach the USB multiplexer at {SocketPath} ({ex.Message}). Reaching a device from oneapp needs macOS with the device connected by USB.", 3);
        }
    }

    /// <summary>The multiplexer's numeric id for a device given its UDID (serial number), from <c>ListDevices</c>.</summary>
    internal static async Task<int> FindDeviceAsync(string udid, CancellationToken cancellationToken)
    {
        using var socket = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var stream = new NetworkStream(socket, ownsSocket: false);
        await stream.WriteAsync(Packet(1, ListRequest()), cancellationToken).ConfigureAwait(false);
        var reply = await ReadReplyAsync(stream, cancellationToken).ConfigureAwait(false);
        var wanted = udid.Replace("-", "", StringComparison.Ordinal);
        var seen = new List<string>();
        int? network = null;
        foreach (var d in Value(reply, "DeviceList")?.Elements("dict") ?? [])
        {
            var props = Value(d, "Properties");
            var serial = props is null ? null : Value(props, "SerialNumber")?.Value;
            var connection = props is null ? null : Value(props, "ConnectionType")?.Value;
            if (serial is null)
            {
                continue;
            }

            seen.Add(serial + (connection is null ? "" : " (" + connection + ")"));
            if (serial.Replace("-", "", StringComparison.Ordinal).Equals(wanted, StringComparison.OrdinalIgnoreCase) && int.TryParse(Value(d, "DeviceID")?.Value, out var id))
            {
                // A cable is preferred; a device paired over the network is listed too and reached the same way.
                if (connection is null or "USB")
                {
                    return id;
                }

                network ??= id;
            }
        }

        if (network is { } n)
        {
            return n;
        }

        throw new CliException("usbmux_no_device", $"The USB multiplexer does not list the device {udid}. Listed: " + (seen.Count == 0 ? "none" : string.Join(", ", seen)) + ". Wake and unlock it, and connect it by cable or pair it over the network.", 3);
    }

    /// <summary>Opens a byte stream to TCP port <paramref name="port"/> on the device.</summary>
    internal static async Task<Stream> ConnectAsync(string udid, int port, CancellationToken cancellationToken)
    {
        var id = await FindDeviceAsync(udid, cancellationToken).ConfigureAwait(false);
        var socket = await OpenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var stream = new NetworkStream(socket, ownsSocket: true);
            await stream.WriteAsync(Packet(2, ConnectRequest(id, port)), cancellationToken).ConfigureAwait(false);
            var reply = await ReadReplyAsync(stream, cancellationToken).ConfigureAwait(false);
            var number = Value(reply, "Number")?.Value;
            if (number != "0")
            {
                var why = number switch { "2" => "the device refused: nothing is listening on that port, or the app is not running", "3" => "the port is not reachable on this device", "5" => "the request was malformed", _ => "result " + number };
                throw new CliException("usbmux_connect_failed", $"Cannot open port {port} on {udid} through the USB multiplexer: {why}.", 3);
            }

            return stream;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
