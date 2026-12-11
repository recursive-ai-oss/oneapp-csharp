using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace OneApp.Push;

/// <summary>JSON writing and JWT assembly shared by both senders (RFC 7515 compact serialization, RFC 7519 claims).</summary>
internal static class Jwt
{
    public static byte[] Json(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            write(w);
        }

        return buffer.WrittenSpan.ToArray();
    }

    public static string Base64Url(ReadOnlySpan<byte> data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Header, claims and signature joined by dots; <paramref name="sign"/> signs the ASCII of <c>header.claims</c>.</summary>
    public static string Assemble(byte[] header, byte[] claims, Func<byte[], byte[]> sign)
    {
        string signingInput = Base64Url(header) + "." + Base64Url(claims);
        byte[] signature = sign(Encoding.ASCII.GetBytes(signingInput));
        return signingInput + "." + Base64Url(signature);
    }
}
