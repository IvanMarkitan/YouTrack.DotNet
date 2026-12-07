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
    /// The headers the selected response declares, in document order, each with the schema that types
    /// its value. Every method hands its caller an <c>ApiResponse</c> envelope, so the headers reach it
    /// as the wire strings the server sent; the emitter reads them as their schemas declare.
    /// </summary>
    public IReadOnlyList<HeaderInfo> Headers { get; init; } = [];

    /// <summary>True when <see cref="Headers"/> is not empty.</summary>
    public bool HasHeaders => Headers.Count > 0;

    /// <summary>
    /// The links the selected response declares, in document order: each names an operation a caller
    /// can follow from the response, with the arguments that call supplies. A link is not part of the
    /// body, so it reaches the caller as the route the emitter writes rather than as a payload member.
    /// </summary>
    public IReadOnlyList<LinkInfo> Links { get; init; } = [];

    /// <summary>True when <see cref="Links"/> is not empty.</summary>
    public bool HasLinks => Links.Count > 0;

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
        NodeEquality.SameSequence(Headers, other.Headers) &&
        NodeEquality.SameSequence(Links, other.Links) &&
        Description == other.Description &&
        ContentType == other.ContentType &&
        (Schema is null
            ? other.Schema is null
            : other.Schema is { } schema && NodeEquality.SameSchema(Schema.Value, schema));

    public override int GetHashCode() =>
        Links.Aggregate(
            Headers.Aggregate(
                NodeEquality.Combine(
                    ContentType.GetHashCode() ^ (Description?.GetHashCode() ?? 0),
                    Schema is { } schema ? NodeEquality.HashSchema(schema) : 0),
                static (hash, header) => NodeEquality.Combine(hash, header.GetHashCode())),
            static (hash, link) => NodeEquality.Combine(hash, link.GetHashCode()));
}