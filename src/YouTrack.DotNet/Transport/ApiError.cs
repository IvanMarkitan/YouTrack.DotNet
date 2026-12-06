using System.Net;
using System.Text.Json;

namespace YouTrack.DotNet;

/// <summary>
/// The failure a generated method returns for a non-success status: the status code, the
/// request URI and the raw body, with the body parsed when it is JSON.
/// </summary>
/// <param name="StatusCode">The HTTP status code the server answered with.</param>
/// <param name="RequestUri">The full request URI, when known.</param>
/// <param name="Body">The raw response body, which usually carries the error message.</param>
public sealed record ApiError(HttpStatusCode StatusCode, Uri? RequestUri, string Body)
{
    /// <summary>
    /// The body parsed as a JSON value, or null when it is empty or not JSON. YouTrack
    /// usually answers with <c>{"error":"...","error_description":"..."}</c>, so the text is
    /// read from the payload rather than guessed at here.
    /// </summary>
    public JsonElement? Content { get; init; }

    /// <summary>A one-line summary of the failure.</summary>
    public string Message => $"YouTrack returned {(int)StatusCode} ({StatusCode}) for {RequestUri}.";

    /// <summary>Reads a failure, parsing its body when the body is JSON.</summary>
    /// <param name="statusCode">The HTTP status code the server answered with.</param>
    /// <param name="requestUri">The full request URI, when known.</param>
    /// <param name="body">The raw response body.</param>
    public static ApiError Read(HttpStatusCode statusCode, Uri? requestUri, string body) =>
        new(statusCode, requestUri, body) { Content = Parse(body) };

    private static JsonElement? Parse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}