using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed record ResponseInfo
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
    public string? Model { get; init; }

    /// <summary>True when the document selected a representation, whether or not it declared a
    /// schema; a response whose content map is empty or absent stays false.</summary>
    public bool HasContent { get; init; }

    /// <summary>
    /// True when the selected response declares a non-empty <c>headers</c> map. Every method hands
    /// its caller an <c>ApiResponse</c> envelope, so these headers reach it; a response with headers
    /// but no body still stops being void.
    /// </summary>
    public bool HasHeaders { get; init; }

    /// <summary>
    /// The selected response's own <c>description</c> as the document writes it, or
    /// <see langword="null"/> when it writes none. The method's <c>returns</c> tag takes this text
    /// when it exists and falls back to a fixed sentence otherwise.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>The representation the response carries; JSON when the document does not say.</summary>
    public string ContentType { get; init; } = "application/json";

    public bool Equals(ResponseInfo? other) =>
        other is not null &&
        SchemaPointer == other.SchemaPointer &&
        Model == other.Model &&
        HasContent == other.HasContent &&
        HasHeaders == other.HasHeaders &&
        Description == other.Description &&
        ContentType == other.ContentType &&
        (Schema is null
            ? other.Schema is null
            : other.Schema is { } schema && NodeEquality.SameSchema(Schema.Value, schema));

    public override int GetHashCode() =>
        NodeEquality.Combine(
            ContentType.GetHashCode() ^ (Description?.GetHashCode() ?? 0),
            Schema is { } schema ? NodeEquality.HashSchema(schema) : 0);
}