using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace OneApp.Browser;

/// <summary>The page-facing services of the host: the fetch function and JSON helpers over it.</summary>
public static partial class BrowserHost
{
    private static IHostFetch? s_fetch;

    /// <summary>
    /// The fetch used by <see cref="GetJsonAsync{T}"/> and <see cref="PostJsonAsync{TRequest, TResponse}"/>. Defaults to the page's own
    /// function (<c>boot({ fetch })</c> in the bridge module, else the browser's <c>fetch</c> with credentials included). Set it
    /// in tests or to wrap the default. Call on the UI thread.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public static IHostFetch Fetch
    {
        get => s_fetch ??= new JsHostFetch();
        set => s_fetch = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Opens the browser's print dialog for the page, as <c>window.print()</c>. The browser lays the page out with its own <c>@media print</c> and <c>@page</c> handling and
    /// fires <c>beforeprint</c> and <c>afterprint</c> on <c>window</c>; nothing here changes that. Call on the UI thread.
    /// </summary>
    [SupportedOSPlatform("browser")]
    public static void Print() => Internal.Interop.PrintPage();

    /// <summary>
    /// The browser's device pixel ratio: the display's scale times the page zoom the person set with the browser's own controls. The browser owns zoom in this host (components
    /// lay out by Chrome's rules at whatever size it gives), so this only reports it; there is no setter, and the page's layout is never fought over it. Call on the UI thread.
    /// </summary>
    [SupportedOSPlatform("browser")]
    public static double DevicePixelRatio => Internal.Interop.DevicePixelRatio();

    /// <summary>GETs <paramref name="url"/> and reads the JSON body with the generated metadata <paramref name="type"/>.</summary>
    /// <typeparam name="T">The body type; pass its <see cref="JsonTypeInfo{T}"/> from a <see cref="JsonSerializerContext"/> so no reflection is used.</typeparam>
    /// <param name="url">An absolute URL, or one relative to the page.</param>
    /// <param name="type">The source-generated type information.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The deserialised body.</returns>
    /// <exception cref="HostFetchException">The request failed, the status was not 2xx, or the body was not valid JSON for <typeparamref name="T"/>.</exception>
    public static async Task<T> GetJsonAsync<T>(string url, JsonTypeInfo<T> type, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        return Read(await Fetch.SendAsync(new HostRequest("GET", url), cancellationToken).ConfigureAwait(false), type);
    }

    /// <summary>POSTs <paramref name="body"/> as JSON to <paramref name="url"/> and reads the JSON answer.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <typeparam name="TResponse">The response body type.</typeparam>
    /// <param name="url">An absolute URL, or one relative to the page.</param>
    /// <param name="body">The value to send.</param>
    /// <param name="requestType">Source-generated type information for <typeparamref name="TRequest"/>.</param>
    /// <param name="responseType">Source-generated type information for <typeparamref name="TResponse"/>.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The deserialised answer.</returns>
    /// <exception cref="HostFetchException">The request failed, the status was not 2xx, or the answer was not valid JSON for <typeparamref name="TResponse"/>.</exception>
    public static async Task<TResponse> PostJsonAsync<TRequest, TResponse>(
        string url, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(requestType);
        var request = new HostRequest("POST", url)
        {
            Headers = new Dictionary<string, string> { ["Content-Type"] = "application/json" },
            Body = JsonSerializer.Serialize(body, requestType),
        };
        return Read(await Fetch.SendAsync(request, cancellationToken).ConfigureAwait(false), responseType);
    }

    private static T Read<T>(HostResponse response, JsonTypeInfo<T> type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (!response.IsSuccess)
        {
            throw new HostFetchException($"HTTP {response.Status} {response.StatusText}".TrimEnd(), response);
        }

        try
        {
            return JsonSerializer.Deserialize(response.Body, type) ?? throw new HostFetchException("The response body was JSON null.", response);
        }
        catch (JsonException e)
        {
            throw new HostFetchException("The response body was not the expected JSON: " + e.Message, response);
        }
    }
}

/// <summary>The default <see cref="IHostFetch"/>: calls the bridge module's <c>hostFetch</c>, which uses the function the page configured.</summary>
internal sealed partial class JsHostFetch : IHostFetch
{
    public async Task<HostResponse> SendAsync(HostRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsBrowser())
        {
            throw new HostFetchException("The host fetch needs a browser; set BrowserHost.Fetch outside one.");
        }

        string[] headers = [.. request.Headers.SelectMany(h => new[] { h.Key, h.Value })];
        string json;
        try
        {
            json = await Call(request.Method, request.Url, headers, request.Body).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (JSException e)
        {
            throw new HostFetchException(e.Message);
        }

        WireResponse wire = JsonSerializer.Deserialize(json, HostJson.Default.WireResponse)
            ?? throw new HostFetchException("The bridge returned no response.");
        return new HostResponse(wire.Status, wire.StatusText, wire.Body) { Headers = wire.Headers };
    }

    [SupportedOSPlatform("browser")]
    [JSImport("hostFetch", "oneui-bridge")]
    private static partial Task<string> Call(string method, string url, [JSMarshalAs<JSType.Array<JSType.String>>] string[] headers, string? body);
}

internal sealed class WireResponse
{
    public int Status { get; set; }

    public string StatusText { get; set; } = "";

    public string Body { get; set; } = "";

    public Dictionary<string, string> Headers { get; set; } = [];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WireResponse))]
[JsonSerializable(typeof(string))]
internal sealed partial class HostJson : JsonSerializerContext
{
}

/// <summary>JSON text helpers that need no reflection.</summary>
internal static class JsonText
{
    /// <summary>Returns <paramref name="s"/> as a JSON string literal.</summary>
    internal static string Quote(string s) => JsonSerializer.Serialize(s, HostJson.Default.String);
}
