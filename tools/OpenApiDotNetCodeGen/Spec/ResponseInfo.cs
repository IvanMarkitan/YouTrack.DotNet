using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed class ResponseInfo
{
    public static ResponseInfo None { get; } = new() { Schema = null };

    public JsonElement? Schema { get; init; }

    /// <summary>
    /// The JSON pointer that reaches <see cref="Schema"/>, so a <c>$defs</c> container beside it
    /// can be registered under the pointer the document writes to reach it.
    /// </summary>
    public string? SchemaPointer { get; init; }

    /// <summary>
    /// The C# model the loader registered an inline object response as, or <see langword="null"/>
    /// when the body is typed another way — a reference, a union, an array or raw JSON.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>True when the document selected a representation, whether or not it declared a
    /// schema; a response whose content map is empty or absent stays false.</summary>
    public bool HasContent { get; init; }

    /// <summary>
    /// True when the selected response declares a non-empty <c>headers</c> map. The method then
    /// hands its caller the headers beside the body through an <c>ApiResponse</c> envelope, and a
    /// response with headers but no body still stops being void.
    /// </summary>
    public bool HasHeaders { get; init; }

    /// <summary>The representation the response carries; JSON when the document does not say.</summary>
    public string ContentType { get; init; } = "application/json";
}