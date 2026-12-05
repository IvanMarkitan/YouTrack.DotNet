using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YouTrack.DotNet;

/// <summary>
/// Hand-written HTTP plumbing for the generated YouTrack REST client. The typed
/// operations live in the <c>Features</c> folder and extend this partial class.
/// </summary>
/// <remarks>
/// An instance is safe for concurrent calls and keeps no per-request state. It owns an
/// <see cref="HttpClient"/> only when it was constructed with a base URL and token; wrapping an
/// existing client leaves ownership and the <c>Authorization</c> header to the caller.
/// </remarks>
public sealed partial class YouTrackClient : IYouTrackApi, IDisposable
{
    /// <summary>The API root published by the OpenAPI document.</summary>
    /// <remarks>
    /// A placeholder from the spec, not a working installation. Pass the API root of your own
    /// server to the constructor.
    /// </remarks>
    public static readonly Uri DefaultBaseUrl = new("https://youtrack.example.com/api/");

    private static readonly JsonSerializerOptions SerializerOptions = YouTrackJson.Options;

    private readonly HttpClient _httpClient;
    private readonly bool _disposeHttpClient;
    private readonly Uri _baseUri;

    /// <summary>
    /// Wraps an existing <see cref="HttpClient"/>, using its base address when one
    /// is set and <see cref="DefaultBaseUrl"/> otherwise. The client is not disposed
    /// by this instance.
    /// </summary>
    /// <param name="httpClient">The client whose connection pool and handler chain are reused.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="httpClient"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// The <c>Authorization</c> header is not added or copied: configure it on
    /// <paramref name="httpClient"/> before calling this constructor. The base address is
    /// normalized to end with <c>/</c>; relative routes are resolved against it.
    /// </remarks>
    public YouTrackClient(HttpClient httpClient)
        : this(httpClient, disposeHttpClient: false)
    {
    }

    /// <summary>
    /// Creates a client for a YouTrack installation that authenticates every request
    /// with a permanent token.
    /// </summary>
    /// <param name="baseUrl">
    /// The API root, for example <c>https://host/api</c>. A trailing slash is optional.
    /// </param>
    /// <param name="permanentToken">A YouTrack permanent token, sent as a bearer token.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="baseUrl"/> or <paramref name="permanentToken"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="baseUrl"/> or <paramref name="permanentToken"/> is empty or whitespace.
    /// </exception>
    /// <exception cref="UriFormatException">
    /// <paramref name="baseUrl"/> is not a valid absolute URI.
    /// </exception>
    /// <remarks>
    /// This constructor creates and owns the <see cref="HttpClient"/>, so disposing the client also
    /// disposes the connection pool. The base URL must include the deployment path (<c>/api</c>);
    /// it is not appended for you.
    /// </remarks>
    public YouTrackClient(string baseUrl, string permanentToken)
        : this(new HttpClient(), disposeHttpClient: true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

        _baseUri = NormalizeBaseUri(new Uri(baseUrl, UriKind.Absolute));
        _httpClient.BaseAddress = _baseUri;
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", permanentToken);
    }

    private YouTrackClient(HttpClient httpClient, bool disposeHttpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        _httpClient = httpClient;
        _disposeHttpClient = disposeHttpClient;
        _baseUri = httpClient.BaseAddress is { } address ? NormalizeBaseUri(address) : DefaultBaseUrl;
    }

    private static Uri NormalizeBaseUri(Uri uri) =>
        uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");

    /// <summary>
    /// Builds a request URI whose query keeps the RFC 3986 reserved characters literal in
    /// the parameters a document declares with <c>allowReserved</c>.
    /// </summary>
    /// <param name="relativePath">The route with its path values already escaped.</param>
    /// <param name="query">The query pairs in the order they are sent.</param>
    /// <param name="allowReserved">
    /// The wire names of the pairs whose value is percent-encoded except for the reserved
    /// characters; every other pair is encoded in full.
    /// </param>
    private Uri BuildUriReserved(
        string relativePath,
        List<KeyValuePair<string, string?>> query,
        params string[] allowReserved) =>
        BuildUri(relativePath, query, null, allowReserved);

    private Uri BuildUri(
        string relativePath,
        List<KeyValuePair<string, string?>>? query = null,
        string? rawQuery = null,
        string[]? allowReserved = null)
    {
        var builder = new StringBuilder(relativePath);
        if (!string.IsNullOrEmpty(rawQuery))
        {
            builder.Append('?').Append(rawQuery);
        }
        else if (query is { Count: > 0 })
        {
            builder.Append('?');
            for (var index = 0; index < query.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append('&');
                }

                builder.Append(Uri.EscapeDataString(query[index].Key));
                builder.Append('=');
                builder.Append(allowReserved is not null && Array.IndexOf(allowReserved, query[index].Key) >= 0
                    ? ReservedQueryValue(query[index].Value)
                    : Uri.EscapeDataString(query[index].Value ?? string.Empty));
            }
        }

        return new Uri(_baseUri, builder.ToString());
    }

    /// <summary>
    /// Percent-encodes a query value the way <see cref="Uri.EscapeDataString(string)"/>
    /// does, except for the RFC 3986 reserved characters an <c>allowReserved</c> parameter
    /// keeps literal. The four that would end the pair or the query — <c>&amp;</c>,
    /// <c>=</c>, <c>+</c> and <c>#</c> — stay encoded, so a value cannot rewrite the
    /// query around it.
    /// </summary>
    private static string ReservedQueryValue(string? value)
    {
        var escaped = Uri.EscapeDataString(value ?? string.Empty);
        foreach (var (encoded, literal) in ReservedQueryLiterals)
        {
            escaped = escaped.Replace(encoded, literal, StringComparison.Ordinal);
        }

        return escaped;
    }

    private static readonly (string Encoded, string Literal)[] ReservedQueryLiterals =
    [
        ("%21", "!"), ("%24", "$"), ("%27", "'"), ("%28", "("), ("%29", ")"),
        ("%2A", "*"), ("%2C", ","), ("%2F", "/"), ("%3A", ":"), ("%3B", ";"),
        ("%3F", "?"), ("%40", "@"), ("%5B", "["), ("%5D", "]"),
    ];

    /// <summary>
    /// Fills the <c>{name}</c> placeholders of an <see cref="ApiEndpoints"/> template with
    /// already-escaped path values, in the order the placeholders appear.
    /// </summary>
    private static string BuildPath(string template, params string[] values)
    {
        var builder = new StringBuilder(template.Length);
        var value = 0;

        for (var index = 0; index < template.Length; index++)
        {
            if (template[index] != '{')
            {
                builder.Append(template[index]);
                continue;
            }

            var end = template.IndexOf('}', index + 1);
            if (end < 0 || value >= values.Length)
            {
                throw new FormatException($"Route template '{template}' has an unmatched or unbound placeholder.");
            }

            builder.Append(values[value++]);
            index = end;
        }

        return builder.ToString();
    }

    private static HttpContent JsonBody<T>(T body, string contentType = "application/json") =>
        new StringContent(JsonSerializer.Serialize(body, SerializerOptions), Encoding.UTF8, contentType);

    private static HttpContent FormBody<T>(T body) =>
        new FormUrlEncodedContent(FormEntries(JsonSerializer.SerializeToElement(body, SerializerOptions)));

    private static IEnumerable<KeyValuePair<string, string>> FormEntries(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in property.Value.EnumerateArray())
                {
                    yield return new KeyValuePair<string, string>(property.Name, FormValue(item));
                }
            }
            else
            {
                yield return new KeyValuePair<string, string>(property.Name, FormValue(property.Value));
            }
        }
    }

    private static string FormValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        _ => value.GetRawText(),
    };

    /// <summary>Builds an <c>application/x-www-form-urlencoded</c> query string.</summary>
    private static string? FormQueryString(JsonElement? value) =>
        value is { } element && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            ? string.Join(
                '&',
                FormEntries(element).Select(entry =>
                    Uri.EscapeDataString(entry.Key) + "=" +
                    Uri.EscapeDataString(entry.Value).Replace("%20", "+", StringComparison.Ordinal)))
            : null;

    /// <summary>Builds a query string from a JSON value.</summary>
    private static string? JsonQueryString(JsonElement? value) =>
        value is { } element && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            ? element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : Uri.EscapeDataString(element.GetRawText())
            : null;

    private async Task<T?> SendAsync<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var payload = await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(payload) ? default : JsonSerializer.Deserialize<T>(payload, SerializerOptions);
    }

    /// <summary>
    /// Sends the request and deserializes a body the signature cannot make nullable. A success
    /// that carries no body, or one that names no value, is a contract violation, so it throws
    /// rather than handing the caller a null the return type denies.
    /// </summary>
    private async Task<T> SendRequiredAsync<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var payload = await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new InvalidOperationException(
                $"The response to {request.Method} {request.RequestUri} carried no body.");
        }

        return JsonSerializer.Deserialize<T>(payload, SerializerOptions)
            ?? throw new InvalidOperationException(
                $"The response to {request.Method} {request.RequestUri} deserialized to null.");
    }

    private async Task SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        _ = await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);

    private async Task<string> SendTextAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken) =>
        await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);

    private async Task<byte[]> SendBytesAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new YouTrackApiException(response.StatusCode, request.RequestUri, payload);
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<ApiResponse> SendEnvelopeAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        return new ApiResponse(envelope.StatusCode, envelope.Headers);
    }

    private async Task<ApiResponse<T>> SendEnvelopeAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        var value = string.IsNullOrWhiteSpace(envelope.Payload)
            ? default!
            : JsonSerializer.Deserialize<T>(envelope.Payload, SerializerOptions)!;
        return new ApiResponse<T>(value, envelope.StatusCode, envelope.Headers);
    }

    private async Task<ApiResponse<IReadOnlyList<T>>> SendArrayEnvelopeAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<T> items = Array.Empty<T>();
        if (!string.IsNullOrWhiteSpace(envelope.Payload))
        {
            items = JsonSerializer.Deserialize<List<T>>(envelope.Payload, SerializerOptions) ?? items;
        }

        return new ApiResponse<IReadOnlyList<T>>(items, envelope.StatusCode, envelope.Headers);
    }

    private async Task<ApiResponse<string>> SendTextEnvelopeAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        return new ApiResponse<string>(envelope.Payload, envelope.StatusCode, envelope.Headers);
    }

    private async Task<ApiResponse<byte[]>> SendBytesEnvelopeAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new YouTrackApiException(response.StatusCode, request.RequestUri, body);
        }

        var payload = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return new ApiResponse<byte[]>(payload, response.StatusCode, CollectHeaders(response));
    }

    private async Task<string> ExecuteAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        (await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false)).Payload;

    private async Task<ResponseEnvelope> SendAndReadAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new YouTrackApiException(response.StatusCode, request.RequestUri, payload);
        }

        return new ResponseEnvelope(payload, response.StatusCode, CollectHeaders(response));
    }

    /// <summary>
    /// Copies the response headers, content headers included, into one case-insensitive map. A
    /// header sent more than once is joined the way the specification combines its values.
    /// </summary>
    private static IReadOnlyDictionary<string, string> CollectHeaders(HttpResponseMessage response)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in response.Headers)
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        foreach (var header in response.Content.Headers)
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        return headers;
    }

    private readonly record struct ResponseEnvelope(
        string Payload,
        HttpStatusCode StatusCode,
        IReadOnlyDictionary<string, string> Headers);

    /// <summary>
    /// Disposes the underlying <see cref="HttpClient"/> when this instance created it. A wrapped
    /// client is left open for its owner.
    /// </summary>
    public void Dispose()
    {
        if (_disposeHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}