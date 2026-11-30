using System.Text;

namespace OneApp.Rendering;

/// <summary>
/// Reads the bytes of a <c>data:</c> URL (RFC 2397): <c>data:[&lt;media type&gt;][;base64],&lt;data&gt;</c>. A page can put a small image straight in
/// <c>src</c> or <c>url()</c> this way. The text is untrusted, so it is checked and bounded; anything malformed gives no bytes.
/// </summary>
internal static class DataUri
{
    /// <summary>The most decoded bytes accepted from one data URL.</summary>
    public const int MaxBytes = 8 * 1024 * 1024;

    /// <summary>True when the address starts like a data URL.</summary>
    public static bool IsDataUri(string? address) => address is not null && address.StartsWith("data:", StringComparison.OrdinalIgnoreCase);

    /// <summary>Decodes a data URL.</summary>
    /// <param name="address">The whole URL.</param>
    /// <param name="bytes">The decoded payload.</param>
    /// <returns>False when the URL is malformed, its base64 is invalid, or the payload is over <see cref="MaxBytes"/>.</returns>
    public static bool TryDecode(string address, out byte[] bytes)
    {
        bytes = [];
        if (!IsDataUri(address))
        {
            return false;
        }

        var comma = address.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0)
        {
            return false;
        }

        var header = address.AsSpan(5, comma - 5);
        var payload = address.AsSpan(comma + 1);
        var base64 = header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase);
        return base64 ? TryDecodeBase64(payload, out bytes) : TryDecodePercent(payload, out bytes);
    }

    private static bool TryDecodeBase64(ReadOnlySpan<char> text, out byte[] bytes)
    {
        bytes = [];
        // Base64 inside a URL may be percent-escaped (+ as %2B); undo that first, then decode.
        var plain = text.Contains('%') ? Uri.UnescapeDataString(text.ToString()) : text.ToString();
        if (plain.Length / 4 * 3 > MaxBytes)
        {
            return false;
        }

        var buffer = new byte[(plain.Length / 4 * 3) + 3];
        if (!Convert.TryFromBase64String(plain, buffer, out var written))
        {
            return false;
        }

        bytes = buffer.AsSpan(0, written).ToArray();
        return true;
    }

    private static bool TryDecodePercent(ReadOnlySpan<char> text, out byte[] bytes)
    {
        bytes = [];
        var output = new List<byte>(Math.Min(text.Length, 4096));
        Span<byte> utf8 = stackalloc byte[4];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '%')
            {
                if (i + 2 >= text.Length)
                {
                    return false;
                }

                if (!TryHex(text[i + 1], out var hi) || !TryHex(text[i + 2], out var lo))
                {
                    return false;
                }

                output.Add((byte)((hi << 4) | lo));
                i += 2;
            }
            else if (c < 0x80)
            {
                output.Add((byte)c);
            }
            else
            {
                var length = char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
                var n = Encoding.UTF8.GetBytes(text.Slice(i, length), utf8);
                for (var k = 0; k < n; k++)
                {
                    output.Add(utf8[k]);
                }

                i += length - 1;
            }

            if (output.Count > MaxBytes)
            {
                return false;
            }
        }

        bytes = [.. output];
        return true;
    }

    private static bool TryHex(char c, out int value)
    {
        value = c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1,
        };
        return value >= 0;
    }
}
