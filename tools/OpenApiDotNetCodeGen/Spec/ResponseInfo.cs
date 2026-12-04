using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed class ResponseInfo
{
    public static ResponseInfo None { get; } = new() { Schema = null };

    public JsonElement? Schema { get; init; }

    /// <summary>
    /// The C# model the loader registered an inline object response as, or <see langword="null"/>
    /// when the body is typed another way — a reference, a union, an array or raw JSON.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>True when the document selected a representation, whether or not it declared a
    /// schema; a response whose content map is empty or absent stays false.</summary>
    public bool HasContent { get; init; }

    /// <summary>The representation the response carries; JSON when the document does not say.</summary>
    public string ContentType { get; init; } = "application/json";
}