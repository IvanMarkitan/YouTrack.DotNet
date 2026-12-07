using System.Net;
using System.Net.Http.Headers;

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
    public ApiResponse(
        HttpStatusCode statusCode,
        IReadOnlyDictionary<string, string> headers,
        ApiError? error = null)
    {
        StatusCode = statusCode;
        Headers = headers;
        Error = error;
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
    /// The failure a non-2xx status produces: the status code, the request URI, the raw body
    /// and that body parsed as JSON. It is null for a successful response, and a failed method
    /// returns its envelope rather than throwing.
    /// </summary>
    public ApiError? Error { get; }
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
    public ApiResponse(
        T data,
        HttpStatusCode statusCode,
        IReadOnlyDictionary<string, string> headers,
        ApiError? error = null)
        : base(statusCode, headers, error)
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
}