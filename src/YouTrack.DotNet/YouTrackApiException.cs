using System.Net;

namespace YouTrack.DotNet;

/// <summary>Thrown when YouTrack answers with a non-success status code.</summary>
/// <remarks>
/// The message is a one-line summary; <see cref="ResponseBody"/> carries YouTrack's own error
/// payload, usually <c>{"error":"...","error_description":"..."}</c>. The client does not retry or
/// translate status codes, so the exception is the only failure signal.
/// </remarks>
public sealed class YouTrackApiException : Exception
{
    /// <summary>Creates the exception for a failed API response.</summary>
    /// <param name="statusCode">The HTTP status code returned by the server.</param>
    /// <param name="requestUri">The full request URI, when known.</param>
    /// <param name="responseBody">The raw response body, which usually carries the error message.</param>
    public YouTrackApiException(HttpStatusCode statusCode, Uri? requestUri, string responseBody)
        : base($"YouTrack returned {(int)statusCode} ({statusCode}) for {requestUri}.")
    {
        StatusCode = statusCode;
        RequestUri = requestUri;
        ResponseBody = responseBody;
    }

    /// <summary>The HTTP status code returned by the server.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>The request URI that failed, when known.</summary>
    public Uri? RequestUri { get; }

    /// <summary>The raw response body, which usually carries YouTrack's error message.</summary>
    public string ResponseBody { get; }
}