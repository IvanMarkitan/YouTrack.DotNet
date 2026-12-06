using System.Net;

namespace YouTrack.DotNet;

/// <summary>
/// The status code and headers of a response, for a method whose response carries no body.
/// </summary>
/// <remarks>
/// Every generated method answers an envelope, so the status code is always available and a
/// response header has somewhere to go even when the document declares none.
/// </remarks>
public class ApiResponse
{
    /// <summary>Creates the envelope of a response that carries no body.</summary>
    /// <param name="statusCode">The HTTP status code the server answered with.</param>
    /// <param name="headers">The response headers, keyed case-insensitively.</param>
    public ApiResponse(HttpStatusCode statusCode, IReadOnlyDictionary<string, string> headers)
    {
        StatusCode = statusCode;
        Headers = headers;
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
    /// The raw body of a failed response. The client throws <see cref="YouTrackApiException"/>
    /// on a non-success status instead of returning a failed envelope, so this is null.
    /// </summary>
    public string? Error { get; }
}

/// <summary>
/// A generated method's response: the deserialized body together with its status code and
/// headers.
/// </summary>
/// <typeparam name="T">The type the response body is deserialized as.</typeparam>
public sealed class ApiResponse<T> : ApiResponse
{
    /// <summary>Creates the envelope of a response that carries a body.</summary>
    /// <param name="data">The deserialized response body.</param>
    /// <param name="statusCode">The HTTP status code the server answered with.</param>
    /// <param name="headers">The response headers, keyed case-insensitively.</param>
    public ApiResponse(T data, HttpStatusCode statusCode, IReadOnlyDictionary<string, string> headers)
        : base(statusCode, headers)
    {
        Data = data;
    }

    /// <summary>The deserialized response body.</summary>
    public T Data { get; }
}