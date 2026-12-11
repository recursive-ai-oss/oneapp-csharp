using System.Security.Cryptography;
using System.Text.Json;

namespace OneApp.Push;

/// <summary>
/// A Google service account's key file (the JSON downloaded from the Cloud console). It signs the RS256 assertion that
/// <see cref="FcmClient"/> exchanges for an OAuth2 access token. The private key is never logged or placed in an exception message.
/// </summary>
public sealed class FcmServiceAccount : IDisposable
{
    private readonly RSA _key;
    private readonly Lock _lock = new();
    private readonly string? _keyId;

    private FcmServiceAccount(RSA key, string projectId, string clientEmail, string? keyId, Uri tokenUri)
    {
        _key = key;
        ProjectId = projectId;
        ClientEmail = clientEmail;
        _keyId = keyId;
        TokenUri = tokenUri;
    }

    /// <summary>The Google Cloud (Firebase) project id the account belongs to.</summary>
    public string ProjectId { get; }

    /// <summary>The account's email address, the assertion's issuer.</summary>
    public string ClientEmail { get; }

    /// <summary>Where the assertion is exchanged for an access token.</summary>
    public Uri TokenUri { get; }

    /// <summary>The OAuth2 scope FCM needs.</summary>
    internal const string Scope = "https://www.googleapis.com/auth/firebase.messaging";

    /// <summary>Reads a key file's JSON.</summary>
    /// <param name="json">The file's text: an object with <c>type</c> <c>service_account</c>, <c>project_id</c>, <c>private_key</c> and <c>client_email</c>.</param>
    /// <returns>The account; dispose it when done.</returns>
    /// <exception cref="ArgumentException">The text is not a service-account key file, or its token address is not https.</exception>
    public static FcmServiceAccount FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw new ArgumentException("The text is not JSON.", nameof(json));
        }

        using (doc)
        {
            JsonElement root = doc.RootElement;
            string? Get(string name) =>
                root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

            if (Get("type") != "service_account")
            {
                throw new ArgumentException("The JSON is not a service-account key file (its type must be service_account).", nameof(json));
            }

            string projectId = Get("project_id") ?? throw new ArgumentException("The key file has no project_id.", nameof(json));
            string email = Get("client_email") ?? throw new ArgumentException("The key file has no client_email.", nameof(json));
            string pem = Get("private_key") ?? throw new ArgumentException("The key file has no private_key.", nameof(json));
            if (!Uri.TryCreate(Get("token_uri") ?? "https://oauth2.googleapis.com/token", UriKind.Absolute, out Uri? tokenUri) || tokenUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new ArgumentException("The key file's token_uri is not an https address.", nameof(json));
            }

            var rsa = RSA.Create();
            try
            {
                rsa.ImportFromPem(pem);
            }
            catch (CryptographicException)
            {
                rsa.Dispose();
                throw new ArgumentException("The key file's private_key is not a PEM-encoded RSA key.", nameof(json));
            }

            return new FcmServiceAccount(rsa, projectId, email, Get("private_key_id"), tokenUri);
        }
    }

    /// <summary>Reads a key file.</summary>
    /// <param name="path">The file's path.</param>
    /// <returns>The account; dispose it when done.</returns>
    /// <exception cref="ArgumentException">The file is not a service-account key file.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static FcmServiceAccount FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return FromJson(File.ReadAllText(path));
    }

    /// <summary>Signs the assertion of RFC 7523 (Google's two-legged OAuth): RS256, valid for an hour.</summary>
    internal string CreateAssertion(DateTimeOffset now)
    {
        byte[] header = Jwt.Json(w =>
        {
            w.WriteStartObject();
            w.WriteString("alg", "RS256");
            w.WriteString("typ", "JWT");
            if (_keyId is not null)
            {
                w.WriteString("kid", _keyId);
            }

            w.WriteEndObject();
        });
        byte[] claims = Jwt.Json(w =>
        {
            w.WriteStartObject();
            w.WriteString("iss", ClientEmail);
            w.WriteString("scope", Scope);
            w.WriteString("aud", TokenUri.AbsoluteUri);
            w.WriteNumber("iat", now.ToUnixTimeSeconds());
            w.WriteNumber("exp", now.AddHours(1).ToUnixTimeSeconds());
            w.WriteEndObject();
        });
        return Jwt.Assemble(header, claims, data =>
        {
            lock (_lock)
            {
                return _key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
        });
    }

    /// <summary>Releases the key.</summary>
    public void Dispose() => _key.Dispose();
}
