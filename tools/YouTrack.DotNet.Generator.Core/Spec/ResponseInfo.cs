using System.Text.Json;

namespace YouTrack.DotNet.Generator;

internal sealed class ResponseInfo
{
    public static ResponseInfo None { get; } = new() { Schema = null };

    public JsonElement? Schema { get; init; }

    /// <summary>The representation the response carries; JSON when the document does not say.</summary>
    public string ContentType { get; init; } = "application/json";
}