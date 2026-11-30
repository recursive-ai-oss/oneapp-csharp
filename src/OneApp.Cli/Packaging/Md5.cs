using System.Buffers.Binary;
using System.Numerics;

namespace OneApp.Cli.Packaging;

/// <summary>
/// MD5 as RFC 1321 defines it. It is here only because Debian's <c>md5sums</c> file is MD5 by definition (a change-detection list, not a
/// security measure); nothing else in the tool uses it.
/// </summary>
internal static class Md5
{
    private static readonly int[] Shifts =
    [
        7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22,
        5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20,
        4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23,
        6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21,
    ];

    // K[i] = floor(2^32 * abs(sin(i + 1))), the table RFC 1321 gives.
    private static readonly uint[] K = Enumerable.Range(0, 64).Select(i => (uint)(long)Math.Floor(4294967296.0 * Math.Abs(Math.Sin(i + 1)))).ToArray();

    public static byte[] Hash(Stream input)
    {
        uint a0 = 0x67452301, b0 = 0xefcdab89, c0 = 0x98badcfe, d0 = 0x10325476;
        var m = new uint[16];
        long total = 0;
        var buffer = new byte[64 * 1024];
        int n;
        var pending = new List<byte>();

        void Process(ReadOnlySpan<byte> b)
        {
            for (var i = 0; i < 16; i++)
            {
                m[i] = BinaryPrimitives.ReadUInt32LittleEndian(b[(i * 4)..]);
            }

            uint a = a0, bb = b0, c = c0, d = d0;
            for (var i = 0; i < 64; i++)
            {
                uint f;
                int g;
                if (i < 16) { f = (bb & c) | (~bb & d); g = i; }
                else if (i < 32) { f = (d & bb) | (~d & c); g = (5 * i + 1) % 16; }
                else if (i < 48) { f = bb ^ c ^ d; g = (3 * i + 5) % 16; }
                else { f = c ^ (bb | ~d); g = 7 * i % 16; }

                f = f + a + K[i] + m[g];
                a = d;
                d = c;
                c = bb;
                bb += BitOperations.RotateLeft(f, Shifts[i]);
            }

            a0 += a;
            b0 += bb;
            c0 += c;
            d0 += d;
        }

        while ((n = input.Read(buffer)) > 0)
        {
            total += n;
            var span = buffer.AsSpan(0, n);
            if (pending.Count > 0)
            {
                var take = Math.Min(64 - pending.Count, span.Length);
                pending.AddRange(span[..take].ToArray());
                span = span[take..];
                if (pending.Count == 64)
                {
                    Process(pending.ToArray());
                    pending.Clear();
                }
            }

            while (span.Length >= 64)
            {
                Process(span[..64]);
                span = span[64..];
            }

            pending.AddRange(span.ToArray());
        }

        // Padding: 0x80, zeros to 56 mod 64, then the bit length as 64 bits little endian.
        pending.Add(0x80);
        while (pending.Count % 64 != 56)
        {
            pending.Add(0);
        }

        var len = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(len, (ulong)total * 8);
        pending.AddRange(len);
        var rest = pending.ToArray();
        for (var i = 0; i < rest.Length; i += 64)
        {
            Process(rest.AsSpan(i, 64));
        }

        var result = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(result, a0);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), b0);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(8), c0);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(12), d0);
        return result;
    }
}
