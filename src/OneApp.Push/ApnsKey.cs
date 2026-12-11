using System.Security.Cryptography;

namespace OneApp.Push;

/// <summary>
/// An APNs authentication key: the <c>.p8</c> file Apple issues (an ECDSA P-256 private key), its key id and the team id.
/// Creates the ES256 provider tokens <see cref="ApnsClient"/> sends. The key's text is never logged or placed in an exception message.
/// </summary>
public sealed class ApnsKey : IDisposable
{
    private readonly ECDsa _key;
    private readonly Lock _lock = new();

    private ApnsKey(ECDsa key, string keyId, string teamId)
    {
        _key = key;
        KeyId = keyId;
        TeamId = teamId;
    }

    /// <summary>The 10-character key id shown with the key in Apple's developer account.</summary>
    public string KeyId { get; }

    /// <summary>The 10-character team id.</summary>
    public string TeamId { get; }

    /// <summary>Reads a key from the PEM text of a <c>.p8</c> file.</summary>
    /// <param name="pem">The file's text (<c>-----BEGIN PRIVATE KEY-----</c> …).</param>
    /// <param name="keyId">The key id.</param>
    /// <param name="teamId">The team id.</param>
    /// <returns>The key; dispose it when done.</returns>
    /// <exception cref="ArgumentException">An argument is empty, or the text is not a P-256 private key.</exception>
    public static ApnsKey FromPem(string pem, string keyId, string teamId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pem);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        ArgumentException.ThrowIfNullOrWhiteSpace(teamId);
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(pem);
            if (key.KeySize != 256)
            {
                throw new ArgumentException("The APNs key must be an ECDSA P-256 private key.", nameof(pem));
            }
        }
        catch (CryptographicException)
        {
            key.Dispose();
            throw new ArgumentException("The text is not a PEM-encoded private key.", nameof(pem));
        }
        catch (ArgumentException)
        {
            key.Dispose();
            throw;
        }

        return new ApnsKey(key, keyId, teamId);
    }

    /// <summary>Reads a key from a <c>.p8</c> file.</summary>
    /// <param name="path">The file's path.</param>
    /// <param name="keyId">The key id.</param>
    /// <param name="teamId">The team id.</param>
    /// <returns>The key; dispose it when done.</returns>
    /// <exception cref="ArgumentException">An argument is empty, or the file is not a P-256 private key.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static ApnsKey FromFile(string path, string keyId, string teamId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return FromPem(File.ReadAllText(path), keyId, teamId);
    }

    /// <summary>Signs a provider token (RFC 7519): header <c>alg ES256, kid</c>, claims <c>iss</c> (team) and <c>iat</c> (seconds).</summary>
    internal string CreateToken(DateTimeOffset now)
    {
        byte[] header = Jwt.Json(w =>
        {
            w.WriteStartObject();
            w.WriteString("alg", "ES256");
            w.WriteString("kid", KeyId);
            w.WriteEndObject();
        });
        byte[] claims = Jwt.Json(w =>
        {
            w.WriteStartObject();
            w.WriteString("iss", TeamId);
            w.WriteNumber("iat", now.ToUnixTimeSeconds());
            w.WriteEndObject();
        });
        // The signature is the fixed-width r||s form JWS requires, which is the BCL's default.
        return Jwt.Assemble(header, claims, data =>
        {
            lock (_lock)
            {
                return _key.SignData(data, HashAlgorithmName.SHA256);
            }
        });
    }

    /// <summary>Releases the key.</summary>
    public void Dispose() => _key.Dispose();
}
