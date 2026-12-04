using System.Net;

namespace YouTrack.DotNet;

/// <summary>
/// The status code and headers of a response whose OpenAPI document declares response headers,
/// for a method that carries no body.
/// </summary>
/// <remarks>
/// A generated method returns this envelope only when the response its document selects declares
/// a non-empty <c>headers</c> map; every other method keeps its bare return type, so the envelope
/// costs nothing on a document that declares none.
/// </remarks>
public class ApiResponse
{
    /// <summary>Creates the envelope of a response that carries headers but no body.</summary>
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
}

/// <summary>
/// A generated method's response when its OpenAPI document declares response headers: the
/// deserialized body together with the headers beside it.
/// </summary>
/// <typeparam name="T">The type the response body is deserialized as.</typeparam>
public sealed class ApiResponse<T> : ApiResponse
{
    /// <summary>Creates the envelope of a response that carries a body and headers.</summary>
    /// <param name="value">The deserialized response body.</param>
    /// <param name="statusCode">The HTTP status code the server answered with.</param>
    /// <param name="headers">The response headers, keyed case-insensitively.</param>
    public ApiResponse(T value, HttpStatusCode statusCode, IReadOnlyDictionary<string, string> headers)
        : base(statusCode, headers)
    {
        Value = value;
    }

    /// <summary>The deserialized response body.</summary>
    public T Value { get; }
}