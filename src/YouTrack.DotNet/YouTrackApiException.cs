using System.Net;

namespace YouTrack.DotNet;

/// <summary>Thrown when YouTrack answers with a non-success status code.</summary>
public sealed class YouTrackApiException : Exception
{
    /// <summary>Creates the exception for a failed API response.</summary>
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