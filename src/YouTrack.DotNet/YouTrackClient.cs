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
    /// or form field keeps literal. The four that would end the pair or the query —
    /// <c>&amp;</c>, <c>=</c>, <c>+</c> and <c>#</c> — stay encoded, so a value cannot
    /// rewrite the query or the form around it.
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

    /// <summary>
    /// Wraps a body that carries bytes so the caller's progress sees them as the transport
    /// copies them, or answers the body unchanged when the caller asked for no reports.
    /// </summary>
    private static HttpContent Progress(HttpContent content, IProgress<long>? progress) =>
        progress is null ? content : new ProgressContent(content, progress);

    /// <summary>
    /// How one field of an <c>application/x-www-form-urlencoded</c> body is written: the
    /// <c>style</c> the document names, its <c>explode</c> when it names one, and whether
    /// the value keeps the reserved characters literal.
    /// </summary>
    private readonly record struct FormField(string Name, string Style = "form", bool? Explode = null, bool AllowReserved = false);

    /// <summary>
    /// Serializes a value as an <c>application/x-www-form-urlencoded</c> body, writing each
    /// field the way its <see cref="FormField"/> says and every other one the way the form
    /// serialization writes it.
    /// </summary>
    private static HttpContent FormBody<T>(T body, params FormField[] fields) =>
        FormContent(FormEntries(JsonSerializer.SerializeToElement(body, YouTrackJson.TypeInfo<T>()), fields));

    /// <summary>
    /// Joins the pairs into an <c>application/x-www-form-urlencoded</c> body, keeping a
    /// value's reserved characters literal when its field declares <c>allowReserved</c>.
    /// </summary>
    private static HttpContent FormContent(IEnumerable<(string Name, string Value, bool AllowReserved)> entries)
    {
        var text = string.Join(
            '&',
            entries.Select(entry =>
                Uri.EscapeDataString(entry.Name) + "=" +
                (entry.AllowReserved
                    ? ReservedQueryValue(entry.Value)
                    : Uri.EscapeDataString(entry.Value).Replace("%20", "+", StringComparison.Ordinal))));
        // Written by hand rather than through FormUrlEncodedContent, which encodes every
        // value in full: the content type is the one that class writes, so only a value
        // whose field keeps its reserved characters travels differently.
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        content.Headers.TryAddWithoutValidation("Content-Type", "application/x-www-form-urlencoded");
        return content;
    }

    private static IEnumerable<(string Name, string Value, bool AllowReserved)> FormEntries(
        JsonElement element,
        FormField[]? fields = null)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (FieldNamed(fields, property.Name) is { } field)
            {
                foreach (var (name, value) in FieldEntries(field, property.Value))
                {
                    yield return (name, value, field.AllowReserved);
                }

                continue;
            }

            foreach (var entry in DefaultEntries(property.Name, property.Value))
            {
                yield return (entry.Name, entry.Value, false);
            }
        }
    }

    /// <summary>The descriptor a field's wire name declares, or <see langword="null"/> when it declares none.</summary>
    private static FormField? FieldNamed(FormField[]? fields, string name)
    {
        if (fields is null)
        {
            return null;
        }

        foreach (var field in fields)
        {
            if (field.Name == name)
            {
                return field;
            }
        }

        return null;
    }

    /// <summary>The pairs a field declared by the document is sent as, under its style and explode.</summary>
    private static IEnumerable<(string Name, string Value)> FieldEntries(FormField field, JsonElement value)
    {
        var explode = field.Explode ?? field.Style == "form";
        switch (field.Style)
        {
            case "deepObject":
                if (value.ValueKind != JsonValueKind.Object)
                {
                    yield return (field.Name, FormValue(value));
                    yield break;
                }

                foreach (var property in value.EnumerateObject())
                {
                    yield return (field.Name + "[" + property.Name + "]", FormValue(property.Value));
                }

                yield break;
            case "spaceDelimited":
            case "pipeDelimited":
                if (value.ValueKind != JsonValueKind.Array)
                {
                    yield return (field.Name, FormValue(value));
                    yield break;
                }

                var separator = field.Style == "spaceDelimited" ? " " : "|";
                yield return (field.Name, string.Join(separator, value.EnumerateArray().Select(FormValue)));
                yield break;
            default:
                if (value.ValueKind == JsonValueKind.Array)
                {
                    if (explode)
                    {
                        foreach (var item in value.EnumerateArray())
                        {
                            yield return (field.Name, FormValue(item));
                        }
                    }
                    else
                    {
                        yield return (field.Name, string.Join(",", value.EnumerateArray().Select(FormValue)));
                    }

                    yield break;
                }

                if (value.ValueKind == JsonValueKind.Object)
                {
                    if (explode)
                    {
                        foreach (var property in value.EnumerateObject())
                        {
                            yield return (property.Name, FormValue(property.Value));
                        }
                    }
                    else
                    {
                        yield return (field.Name, string.Join(",", value.EnumerateObject().Select(property => FormValue(property.Value))));
                    }

                    yield break;
                }

                yield return (field.Name, FormValue(value));
                yield break;
        }
    }

    /// <summary>The pairs a field without an encoding entry is sent as: one per entry, or one for its value.</summary>
    private static IEnumerable<(string Name, string Value)> DefaultEntries(string name, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                yield return (name, FormValue(item));
            }

            yield break;
        }

        yield return (name, FormValue(value));
    }

    private static string FormValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        _ => value.GetRawText(),
    };

    /// <summary>Adds the headers a part's encoding declares to the content carrying it.</summary>
    private static HttpContent WithHeaders(HttpContent content, params (string Name, string Value)[] headers)
    {
        foreach (var (name, value) in headers)
        {
            content.Headers.TryAddWithoutValidation(name, value);
        }

        return content;
    }

    /// <summary>Builds an <c>application/x-www-form-urlencoded</c> query string.</summary>
    private static string? FormQueryString(JsonElement? value) =>
        value is { } element && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            ? string.Join(
                '&',
                FormEntries(element).Select(entry =>
                    Uri.EscapeDataString(entry.Name) + "=" +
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
        HttpCompletionOption completion,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
        return new ApiResponse(envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
    }

    private async Task<ApiResponse<T>> SendEnvelopeAsync<T>(
        HttpRequestMessage request,
        HttpCompletionOption completion,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
        var data = envelope.Error is not null || string.IsNullOrWhiteSpace(envelope.Payload)
            ? default!
            : JsonSerializer.Deserialize<T>(envelope.Payload, YouTrackJson.TypeInfo<T>())!;
        return new ApiResponse<T>(data, envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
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
        HttpCompletionOption completion,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
        if (envelope.Error is not null)
        {
            return new ApiResponse<T>(default!, envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
        }

        if (string.IsNullOrWhiteSpace(envelope.Payload))
        {
            throw new InvalidOperationException(
                $"The response to {request.Method} {request.RequestUri} carried no body.");
        }

        var data = JsonSerializer.Deserialize<T>(envelope.Payload, YouTrackJson.TypeInfo<T>())
            ?? throw new InvalidOperationException(
                $"The response to {request.Method} {request.RequestUri} deserialized to null.");
        return new ApiResponse<T>(data, envelope.StatusCode, envelope.Headers, requestUri: envelope.RequestUri);
    }

    private async Task<ApiResponse<IReadOnlyList<T>>> SendArrayEnvelopeAsync<T>(
        HttpRequestMessage request,
        HttpCompletionOption completion,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<T> items = [];
        if (envelope.Error is null && !string.IsNullOrWhiteSpace(envelope.Payload))
        {
            items = JsonSerializer.Deserialize<List<T>>(envelope.Payload, YouTrackJson.TypeInfo<List<T>>()) ?? items;
        }

        return new ApiResponse<IReadOnlyList<T>>(items, envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
    }

    private async Task<ApiResponse<string>> SendTextEnvelopeAsync(
        HttpRequestMessage request,
        HttpCompletionOption completion,
        CancellationToken cancellationToken)
    {
        var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
        return new ApiResponse<string>(envelope.Payload, envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
    }

    /// <summary>
    /// Sends the request and returns the body without reading it: the transport stops after
    /// the headers, the option the plan recorded, so a caller copies a large download as it
    /// arrives rather than the client buffering it whole. The envelope owns the body, so
    /// disposing the envelope closes the response and returns its connection; a failed
    /// response carries status, headers and <see cref="ApiResponse.Error"/> instead of a
    /// body.
    /// </summary>
    private async Task<ApiResponse<Stream>> SendStreamEnvelopeAsync(
        HttpRequestMessage request,
        HttpCompletionOption completion,
        CancellationToken cancellationToken)
    {
        var response = await _httpClient
            .SendAsync(request, completion, cancellationToken)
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
                    ApiError.Read(response.StatusCode, request.RequestUri, body),
                    request.RequestUri);
            }
        }

        try
        {
            var payload = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return new ApiResponse<Stream>(
                new ResponseStream(payload, response),
                response.StatusCode,
                CollectHeaders(response),
                requestUri: request.RequestUri);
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

    /// <summary>
    /// Sends the request with the completion option the plan recorded and reads the body as a
    /// string: the whole body is needed either way, so a buffered answer is read once here.
    /// </summary>
    private async Task<ResponseEnvelope> SendAndReadAsync(
        HttpRequestMessage request,
        HttpCompletionOption completion,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient
            .SendAsync(request, completion, cancellationToken)
            .ConfigureAwait(false);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var headers = CollectHeaders(response);
        return response.IsSuccessStatusCode
            ? new ResponseEnvelope(payload, response.StatusCode, headers, Error: null, request.RequestUri)
            : new ResponseEnvelope(
                payload,
                response.StatusCode,
                headers,
                ApiError.Read(response.StatusCode, request.RequestUri, payload),
                request.RequestUri);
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

    /// <summary>
    /// A request body that reports the bytes copied out of it: the wrapped content is written
    /// through a stream that counts what it takes, so the last report is the body's length
    /// whether the body is one buffer or a file read in chunks. The first report is zero, so a
    /// caller drawing a bar has a start and an end to place it between.
    /// </summary>
    private sealed class ProgressContent : HttpContent
    {
        private readonly HttpContent _inner;
        private readonly IProgress<long> _progress;

        public ProgressContent(HttpContent inner, IProgress<long> progress)
        {
            _inner = inner;
            _progress = progress;
            foreach (var header in inner.Headers)
            {
                Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken)
        {
            _progress.Report(0);
            await _inner
                .CopyToAsync(new CountingStream(stream, _progress), cancellationToken)
                .ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _inner.Headers.ContentLength ?? 0;
            return _inner.Headers.ContentLength is not null;
        }
    }

    /// <summary>
    /// A write-only stream that adds every write to a running total and reports it, so a
    /// caller sees the bytes the transport took rather than the bytes the body holds. It
    /// never disposes the stream it writes to, which the transport owns.
    /// </summary>
    private sealed class CountingStream : Stream
    {
        private readonly Stream _inner;
        private readonly IProgress<long> _progress;
        private long _written;

        public CountingStream(Stream inner, IProgress<long> progress)
        {
            _inner = inner;
            _progress = progress;
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) =>
            _inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            _inner.Write(buffer, offset, count);
            _progress.Report(_written += count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _inner.Write(buffer);
            _progress.Report(_written += buffer.Length);
        }

        public override async Task WriteAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken)
        {
            await _inner
                .WriteAsync(buffer.AsMemory(offset, count), cancellationToken)
                .ConfigureAwait(false);
            _progress.Report(_written += count);
        }

        public override async ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            _progress.Report(_written += buffer.Length);
        }
    }

    private readonly record struct ResponseEnvelope(
        string Payload,
        HttpStatusCode StatusCode,
        IReadOnlyDictionary<string, string> Headers,
        ApiError? Error,
        Uri? RequestUri);
}