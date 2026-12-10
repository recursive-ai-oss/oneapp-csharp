using System.Text;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>
/// Packs one <see cref="ChangeSet"/> into a single byte buffer for the JavaScript bridge, so a commit crosses the .NET/JavaScript boundary
/// in one call. Layout (all integers are unsigned LEB128 varints):
/// <c>format, protocol version, sequence, string count, pool byte length, op count</c>, then the UTF-16 length of every pooled string,
/// then the pool (all strings back to back, UTF-8), then the ops. Each op is its <see cref="ChangeKind"/> as one byte followed by the
/// fields below; a field that names a string is an index into the pool. Strings are pooled so a repeated tag, class or property name is
/// sent once, and the JavaScript side decodes the whole pool with one call.
/// </summary>
internal sealed class ChangeEncoder
{
    /// <summary>The layout version of the packed buffer; the bridge refuses a buffer it does not know.</summary>
    internal const int Format = 1;

    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private readonly List<string> _strings = [];
    private readonly Buf _ops = new(1024);
    private readonly Buf _pool = new(1024);
    private readonly Buf _lengths = new(256);
    private readonly Buf _head = new(32);
    private byte[] _out = new byte[2048];
    private int _version;

    /// <summary>Encodes a commit. The returned span is valid until the next call.</summary>
    /// <param name="set">The commit.</param>
    /// <returns>The packed buffer.</returns>
    /// <exception cref="ChangeSetException">The commit has a change kind the bridge does not know.</exception>
    public Span<byte> Encode(ChangeSet set)
    {
        _index.Clear();
        _strings.Clear();
        _ops.Clear();
        _pool.Clear();
        _lengths.Clear();
        _head.Clear();

        _version = set.Version;
        IReadOnlyList<Change> changes = set.Changes;
        for (int i = 0; i < changes.Count; i++)
        {
            Write(changes[i]);
        }

        foreach (string s in _strings)
        {
            _lengths.Varint((uint)s.Length);
            _pool.Utf8(s);
        }

        _head.Varint(Format);
        _head.Varint((uint)set.Version);
        _head.Varint64((ulong)set.Sequence);
        _head.Varint((uint)_strings.Count);
        _head.Varint((uint)_pool.Length);
        _head.Varint((uint)changes.Count);

        int total = _head.Length + _lengths.Length + _pool.Length + _ops.Length;
        if (_out.Length < total)
        {
            _out = new byte[Math.Max(total, _out.Length * 2)];
        }

        int at = 0;
        foreach (Buf b in (ReadOnlySpan<Buf>)[_head, _lengths, _pool, _ops])
        {
            b.Span.CopyTo(_out.AsSpan(at));
            at += b.Length;
        }

        return _out.AsSpan(0, total);
    }

    private void Write(in Change c)
    {
        _ops.Byte((byte)c.Kind);
        switch (c.Kind)
        {
            case ChangeKind.CreateElement:
                _ops.Varint(Id(c.Node));
                _ops.Varint(Str(c.Name));
                break;
            case ChangeKind.CreateElementNS:
                _ops.Varint(Id(c.Node));
                _ops.Varint(Str(c.Name));
                _ops.Varint(Str(c.Value));
                break;
            case ChangeKind.Focus:
            case ChangeKind.ShowModal:
            case ChangeKind.ShowDialog:
            case ChangeKind.ShowPopover:
            case ChangeKind.HidePopover:
            case ChangeKind.RequestFullscreen:
                _ops.Varint(Id(c.Node));
                break;
            case ChangeKind.CloseDialog:
            case ChangeKind.TogglePopover:
                // The optional return value or force flag is pooled text; 0 means null and n + 1 is pool entry n.
                _ops.Varint(Id(c.Node));
                _ops.Varint(c.Value is null ? 0 : Str(c.Value) + 1);
                break;
            case ChangeKind.ExitFullscreen:
                break;
            case ChangeKind.ScrollIntoView:
                // Block and inline alignment as pooled text, then the behavior number.
                _ops.Varint(Id(c.Node));
                _ops.Varint(Str(c.Name));
                _ops.Varint(Str(c.Value));
                _ops.Varint(checked((uint)c.Other));
                break;
            case ChangeKind.ScrollTo:
            case ChangeKind.ScrollBy:
                // The two numbers are pooled text; 0 means null (an axis left alone) and n + 1 is pool entry n.
                _ops.Varint(Id(c.Node));
                _ops.Varint(c.Name is null ? 0 : Str(c.Name) + 1);
                _ops.Varint(c.Value is null ? 0 : Str(c.Value) + 1);
                _ops.Varint(checked((uint)c.Other));
                break;
            case ChangeKind.CreateText:
            case ChangeKind.SetText:
                _ops.Varint(Id(c.Node));
                _ops.Varint(Str(c.Value));
                break;
            case ChangeKind.Insert:
            case ChangeKind.Move:
                _ops.Varint(Id(c.Node));
                _ops.Varint(Id(c.Other));
                _ops.Varint(Id(c.Before));
                break;
            case ChangeKind.Remove:
                _ops.Varint(Id(c.Node));
                break;
            case ChangeKind.SetAttribute:
            case ChangeKind.SetStyle:
                _ops.Varint(Id(c.Node));
                _ops.Varint(Str(c.Name));
                _ops.Varint(Str(c.Value));
                break;
            case ChangeKind.SetProperty:
                _ops.Varint(Id(c.Node));
                _ops.Varint(Str(c.Name));
                _ops.Varint(Str(c.Value));
                if (_version >= 4)
                {
                    // Protocol 4 types the value: a kind byte, then one byte for a boolean or eight (little-endian IEEE 754) for a number.
                    _ops.Byte((byte)c.ValueKind);
                    if (c.ValueKind == PropertyKind.Boolean)
                    {
                        _ops.Byte(c.Number != 0 ? (byte)1 : (byte)0);
                    }
                    else if (c.ValueKind == PropertyKind.Number)
                    {
                        _ops.Double(c.Number);
                    }
                }

                break;
            case ChangeKind.RemoveAttribute:
            case ChangeKind.AddClass:
            case ChangeKind.RemoveClass:
            case ChangeKind.RemoveStyle:
            case ChangeKind.AddListener:
            case ChangeKind.RemoveListener:
                _ops.Varint(Id(c.Node));
                _ops.Varint(Str(c.Name));
                break;
            case ChangeKind.AddStyleSheet:
                _ops.Varint(Str(c.Name));
                _ops.Varint(Str(c.Value));
                break;
            default:
                throw new ChangeSetException($"The browser bridge does not know change kind {c.Kind}.");
        }
    }

    // The window and document are the two reserved negative ids (protocol 5); on the wire they are the top of the unsigned range. Any other id is checked.
    private static uint Id(int id) => id is ChangeSetProtocol.WindowNode or ChangeSetProtocol.DocumentNode ? unchecked((uint)id) : checked((uint)id);

    private uint Str(string? s)
    {
        s ??= "";
        if (!_index.TryGetValue(s, out int i))
        {
            i = _strings.Count;
            _index.Add(s, i);
            _strings.Add(s);
        }

        return (uint)i;
    }

    /// <summary>A growable byte buffer with the few writers the encoder needs.</summary>
    private sealed class Buf(int capacity)
    {
        private byte[] _data = new byte[capacity];

        public int Length { get; private set; }

        public ReadOnlySpan<byte> Span => _data.AsSpan(0, Length);

        public void Clear() => Length = 0;

        public void Byte(byte b)
        {
            Ensure(1);
            _data[Length++] = b;
        }

        public void Varint(uint v) => Varint64(v);

        public void Varint64(ulong v)
        {
            Ensure(10);
            while (v >= 0x80)
            {
                _data[Length++] = (byte)(v | 0x80);
                v >>= 7;
            }

            _data[Length++] = (byte)v;
        }

        public void Double(double v)
        {
            Ensure(8);
            System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(_data.AsSpan(Length), v);
            Length += 8;
        }

        public void Utf8(string s)
        {
            Ensure(Encoding.UTF8.GetMaxByteCount(s.Length));
            Length += Encoding.UTF8.GetBytes(s, _data.AsSpan(Length));
        }

        private void Ensure(int more)
        {
            if (Length + more > _data.Length)
            {
                Array.Resize(ref _data, Math.Max(_data.Length * 2, Length + more));
            }
        }
    }
}
