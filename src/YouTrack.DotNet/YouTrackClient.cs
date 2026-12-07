using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YouTrack.DotNet;

/// <summary>
/// Hand-written HTTP plumbing for the generated YouTrack REST client. The typed
/// operations live in the <c>Features</c> folder and extend this partial class.
/// </summary>
/// <remarks>
/// An instance is safe for concurrent calls and keeps no per-request state. It wraps a
/// caller-owned <see cref="HttpClient"/>: ownership and the <c>Authorization</c> header stay
/// with the caller, and this type never disposes the client.
/// </remarks>
public sealed partial class YouTrackClient : IYouTrackApi
{
    /// <summary>The API root published by the OpenAPI document.</summary>
    /// <remarks>
    /// A placeholder from the spec, not a working installation. A wrapped client with no base
    /// address resolves its routes against this one, so set the address of your own server
    /// before wrapping it.
    /// </remarks>
    public static readonly Uri DefaultBaseUrl = new("https://youtrack.example.com/api/");

    private readonly HttpClient _httpClient;
    private readonly Uri _baseUri;

    /// <summary>
    /// Wraps a caller-owned <see cref="HttpClient"/>, using its base address when one
    /// is set and <see cref="DefaultBaseUrl"/> otherwise.
    /// </summary>
    /// <param name="httpClient">The client whose connection pool and handler chain are reused.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="httpClient"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// The <c>Authorization</c> header is not added or copied: configure it on
    /// <paramref name="httpClient"/> before calling this constructor, or register the client
    /// through <c>AddYouTrackApi</c>, which takes the token instead. The base address is
    /// normalized to end with <c>/</c>; relative routes are resolved against it. This instance
    /// never disposes <paramref name="httpClient"/>.
    /// </remarks>
    public YouTrackClient(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        _httpClient = httpClient;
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
        new StringContent(
            JsonSerializer.Serialize(body, YouTrackJson.TypeInfo<T>()),
            Encoding.UTF8,
            contentType);

    private static HttpContent FormBody<T>(T body) =>
        new FormUrlEncodedContent(FormEntries(JsonSerializer.SerializeToElement(body, YouTrackJson.TypeInfo<T>())));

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
                    yield return new(property.Name, FormValue(item));
                }
            }
            else
            {
                yield return new(property.Name, FormValue(property.Value));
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

    private async Task<ApiResponse> SendEnvelopeAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        return new ApiResponse(envelope.StatusCode, envelope.Headers, envelope.Error);
    }

    private async Task<ApiResponse<T>> SendEnvelopeAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        var data = envelope.Error is not null || string.IsNullOrWhiteSpace(envelope.Payload)
            ? default!
            : JsonSerializer.Deserialize<T>(envelope.Payload, YouTrackJson.TypeInfo<T>())!;
        return new ApiResponse<T>(data, envelope.StatusCode, envelope.Headers, envelope.Error);
    }

    /// <summary>
    /// Sends the request and reads a body the signature cannot make nullable. A failed
    /// response carries an error instead of this type, so the envelope keeps its data at the
    /// default; a success that carries no body, or one that deserializes to null, is a
    /// contract violation, so it throws rather than handing the caller an envelope whose data
    /// the return type denies.
    /// </summary>
    private async Task<ApiResponse<T>> SendRequiredEnvelopeAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        if (envelope.Error is not null)
        {
            return new ApiResponse<T>(default!, envelope.StatusCode, envelope.Headers, envelope.Error);
        }

        if (string.IsNullOrWhiteSpace(envelope.Payload))
        {
            throw new InvalidOperationException(
                $"The response to {request.Method} {request.RequestUri} carried no body.");
        }

        var data = JsonSerializer.Deserialize<T>(envelope.Payload, YouTrackJson.TypeInfo<T>())
            ?? throw new InvalidOperationException(
                $"The response to {request.Method} {request.RequestUri} deserialized to null.");
        return new ApiResponse<T>(data, envelope.StatusCode, envelope.Headers);
    }

    private async Task<ApiResponse<IReadOnlyList<T>>> SendArrayEnvelopeAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<T> items = [];
        if (envelope.Error is null && !string.IsNullOrWhiteSpace(envelope.Payload))
        {
            items = JsonSerializer.Deserialize<List<T>>(envelope.Payload, YouTrackJson.TypeInfo<List<T>>()) ?? items;
        }

        return new ApiResponse<IReadOnlyList<T>>(items, envelope.StatusCode, envelope.Headers, envelope.Error);
    }

    private async Task<ApiResponse<string>> SendTextEnvelopeAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
        return new ApiResponse<string>(envelope.Payload, envelope.StatusCode, envelope.Headers, envelope.Error);
    }

    /// <summary>
    /// Sends the request and returns the body without reading it: the transport stops after
    /// the headers, so a caller copies a large download as it arrives rather than the client
    /// buffering it whole. Dispose the body when finished, which closes the response and
    /// returns its connection; a failed response carries status, headers and
    /// <see cref="ApiResponse.Error"/> instead of a body.
    /// </summary>
    private async Task<ApiResponse<Stream>> SendStreamEnvelopeAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            using (response)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return new ApiResponse<Stream>(
                    Stream.Null,
                    response.StatusCode,
                    CollectHeaders(response),
                    ApiError.Read(response.StatusCode, request.RequestUri, body));
            }
        }

        try
        {
            var payload = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse<Stream>(
                new ResponseStream(payload, response),
                response.StatusCode,
                CollectHeaders(response));
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The response body as a stream that owns the exchange it came from, so disposing the body
    /// closes the response and returns its connection instead of leaving one open behind a
    /// stream nobody still holds.
    /// </summary>
    private sealed class ResponseStream : Stream
    {
        private readonly Stream _inner;
        private readonly HttpResponseMessage _response;

        public ResponseStream(Stream inner, HttpResponseMessage response)
        {
            _inner = inner;
            _response = response;
        }

        public override bool CanRead => _inner.CanRead;

        public override bool CanSeek => _inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush() => _inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) =>
            _inner.Read(buffer, offset, count);

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken) =>
            _inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
                _response.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private async Task<ResponseEnvelope> SendAndReadAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var headers = CollectHeaders(response);
        return response.IsSuccessStatusCode
            ? new ResponseEnvelope(payload, response.StatusCode, headers, Error: null)
            : new ResponseEnvelope(
                payload,
                response.StatusCode,
                headers,
                ApiError.Read(response.StatusCode, request.RequestUri, payload));
    }

    /// <summary>
    /// Copies the response headers, content headers included, into one case-insensitive map. A
    /// header sent more than once is joined the way the specification combines its values.
    /// </summary>
    private static IReadOnlyDictionary<string, string> CollectHeaders(HttpResponseMessage response)
    {
        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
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
        IReadOnlyDictionary<string, string> Headers,
        ApiError? Error);
}