using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;

namespace YouTrack.DotNet;

/// <summary>
/// The status code, headers and failure of a response, for a method whose response carries no
/// body.
/// </summary>
/// <remarks>
/// Every generated method answers an envelope, so the status code is always available and a
/// response header has somewhere to go even when the document declares none. A non-success
/// status does not throw: it fills <see cref="Error"/> instead.
/// </remarks>
public class ApiResponse
{
    /// <summary>Creates the envelope of a response that carries no body.</summary>
    /// <param name="statusCode">The HTTP status code the server answered with.</param>
    /// <param name="headers">The response headers, keyed case-insensitively.</param>
    /// <param name="error">The failure, when the status code is not a 2xx success.</param>
    /// <param name="requestUri">The URI the request was sent to, which a relative link resolves against.</param>
    public ApiResponse(
        HttpStatusCode statusCode,
        IReadOnlyDictionary<string, string> headers,
        ApiError? error = null,
        Uri? requestUri = null)
    {
        StatusCode = statusCode;
        Headers = headers;
        Error = error;
        RequestUri = requestUri;
    }

    /// <summary>The HTTP status code the server answered with.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>
    /// The response headers, keyed case-insensitively, with the content headers among them. A
    /// header the server sent more than once is joined with <c>", "</c>, the form the
    /// specification gives a repeated header value.
    /// </summary>
    public IReadOnlyDictionary<string, string> Headers { get; }

    /// <summary>True when <see cref="StatusCode"/> is a 2xx success.</summary>
    public bool IsSuccess => (int)StatusCode is >= 200 and < 300;

    /// <summary>
    /// The URI the request was sent to, which a relative <c>Link</c> target resolves
    /// against. Null when the envelope was built without one.
    /// </summary>
    public Uri? RequestUri { get; }

    /// <summary>
    /// What the server asked the caller to wait for before retrying, read from the
    /// <c>Retry-After</c> header: <see cref="RetryConditionHeaderValue.Delta"/> when the
    /// header carries a delay in seconds, <see cref="RetryConditionHeaderValue.Date"/> when
    /// it carries an HTTP-date. Null when the header is absent or is neither form, which
    /// includes a server that repeated it, since one value is what the header means.
    /// </summary>
    public RetryConditionHeaderValue? RetryAfter =>
        Headers.TryGetValue("Retry-After", out var value) &&
        RetryConditionHeaderValue.TryParse(value, out var retryAfter)
            ? retryAfter
            : null;

    /// <summary>
    /// The target of the <c>rel="next"</c> link in the <c>Link</c> header — RFC 8288 — as a
    /// <see cref="Uri"/>: an absolute target as the server wrote it, a relative one resolved
    /// against <see cref="RequestUri"/>. Null when the response carries no such relation, when
    /// it carries one whose target is not a URI, or when a relative target has no request URI
    /// to resolve against.
    /// </summary>
    public Uri? Next => LinkTarget("next");

    /// <summary>
    /// The failure a non-2xx status produces: the status code, the request URI, the raw body
    /// and that body parsed as JSON. It is null for a successful response, and a failed method
    /// returns its envelope rather than throwing.
    /// </summary>
    public ApiError? Error { get; }

    /// <summary>
    /// The target a <c>Link</c> header names for one relation, resolved the way
    /// <see cref="Next"/> resolves it. A repeated header has already been joined into one
    /// value, so every link-value the response carries is read here.
    /// </summary>
    private Uri? LinkTarget(string relation)
    {
        if (!Headers.TryGetValue("Link", out var header) || string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        foreach (var value in LinkValues(header))
        {
            if (LinkOf(value) is not { } link || !link.Relations.Contains(relation, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (Uri.TryCreate(link.Target, UriKind.Absolute, out var absolute))
            {
                return absolute;
            }

            return RequestUri is not null && Uri.TryCreate(RequestUri, link.Target, out var resolved)
                ? resolved
                : null;
        }

        return null;
    }

    /// <summary>
    /// The link-values of a <c>Link</c> header, split on the commas between them: a comma
    /// inside a target's angle brackets, or inside a quoted parameter, does not end the value.
    /// </summary>
    private static IEnumerable<string> LinkValues(string header)
    {
        var start = 0;
        var inTarget = false;
        var inQuotes = false;
        for (var index = 0; index < header.Length; index++)
        {
            switch (header[index])
            {
                case '<' when !inQuotes:
                    inTarget = true;
                    break;
                case '>' when !inQuotes:
                    inTarget = false;
                    break;
                case '"' when !inTarget:
                    inQuotes = !inQuotes;
                    break;
                case ',' when !inTarget && !inQuotes:
                    yield return header[start..index];
                    start = index + 1;
                    break;
            }
        }

        yield return header[start..];
    }

    /// <summary>
    /// One link-value: the target its angle brackets hold and the relation types its
    /// <c>rel</c> parameter names, a space-separated list quoted as one value. Null when the
    /// value has no bracketed target, which is not a link at all.
    /// </summary>
    private static Link? LinkOf(string value)
    {
        var open = value.IndexOf('<');
        var close = open < 0 ? -1 : value.IndexOf('>', open + 1);
        if (open < 0 || close < 0)
        {
            return null;
        }

        var target = value[(open + 1)..close].Trim();
        if (target.Length == 0)
        {
            return null;
        }

        var relations = new List<string>();
        foreach (var parameter in value[(close + 1)..].Split(';'))
        {
            var separator = parameter.IndexOf('=');
            if (separator < 0 ||
                !parameter[..separator].Trim().Equals("rel", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            relations.AddRange(
                parameter[(separator + 1)..]
                    .Trim()
                    .Trim('"')
                    .Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
        }

        return new Link(target, relations);
    }

    /// <summary>One parsed link-value: its target and the relation types it names.</summary>
    private readonly record struct Link(string Target, IReadOnlyList<string> Relations);
}

/// <summary>
/// A generated method's response: the deserialized body together with its status code and
/// headers.
/// </summary>
/// <remarks>
/// The envelope owns the body when the body is a <see cref="Stream"/>: that stream reads the
/// live connection, so disposing the envelope closes the response and returns the connection
/// instead of leaving one open behind a body nobody still holds. A deserialized model, a
/// string or an array of bytes belongs to the caller, so the envelope leaves it alone.
/// </remarks>
/// <typeparam name="T">The type the response body is deserialized as.</typeparam>
public sealed class ApiResponse<T> : ApiResponse, IDisposable
{
    private readonly T _data;

    /// <summary>Creates the envelope of a response that carries a body.</summary>
    /// <param name="data">The deserialized response body.</param>
    /// <param name="statusCode">The HTTP status code the server answered with.</param>
    /// <param name="headers">The response headers, keyed case-insensitively.</param>
    /// <param name="error">The failure, when the status code is not a 2xx success.</param>
    /// <param name="requestUri">The URI the request was sent to, which a relative link resolves against.</param>
    public ApiResponse(
        T data,
        HttpStatusCode statusCode,
        IReadOnlyDictionary<string, string> headers,
        ApiError? error = null,
        Uri? requestUri = null)
        : base(statusCode, headers, error, requestUri)
    {
        _data = data;
    }

    /// <summary>
    /// The deserialized response body. A failed response carries no body of this type, so
    /// reading this throws: check <see cref="ApiResponse.IsSuccess"/>, or read
    /// <see cref="ApiResponse.Error"/>, when the status may be a failure.
    /// </summary>
    /// <remarks>
    /// A <see cref="Stream"/> body stays readable until the envelope is disposed; any other
    /// body stays readable after that too.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <see cref="ApiResponse.Error"/> is not null, so the response carries no body of this type.
    /// </exception>
    public T Data => Error is null
        ? _data
        : throw new InvalidOperationException(Error.Message);

    /// <summary>
    /// Releases the connection a <see cref="Stream"/> body reads from, by disposing that
    /// stream. A body of any other type belongs to the caller and is left as it is.
    /// </summary>
    public void Dispose()
    {
        if (_data is Stream stream)
        {
            stream.Dispose();
        }
    }

    /// <summary>
    /// Answers this page and then every page the <c>rel="next"</c> link reaches, asking
    /// <paramref name="fetch"/> for each one the previous page named.
    /// </summary>
    /// <remarks>
    /// The walk stops when a page names no next link, so a document that ends takes one
    /// request per page, and when a page names a URI the walk has already visited, so a
    /// server whose second page points back at its first ends the sequence instead of
    /// looping. A page is answered before its link is followed: the page a fetch returns is
    /// the one the next link is read from.
    /// </remarks>
    /// <param name="fetch">
    /// Asks for the page at a URI, with the caller's cancellation token, and answers its
    /// envelope. A page it answers that is not a success usually names no next link, which
    /// ends the walk.
    /// </param>
    /// <param name="cancellationToken">Stops the walk between one page and the next.</param>
    /// <returns>This page, then each page the next link reaches, in order.</returns>
    public async IAsyncEnumerable<ApiResponse<T>> FollowAsync(
        Func<Uri, CancellationToken, Task<ApiResponse<T>>> fetch,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fetch);

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var page = this;
        while (true)
        {
            if (page.RequestUri is { } requestUri)
            {
                visited.Add(requestUri.AbsoluteUri);
            }

            yield return page;

            if (page.Next is not { } next || !visited.Add(next.AbsoluteUri))
            {
                yield break;
            }

            page = await fetch(next, cancellationToken).ConfigureAwait(false);
        }
    }
}