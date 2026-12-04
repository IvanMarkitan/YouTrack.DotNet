using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed class BodyInfo
{
    public required string ContentType { get; init; }

    public required JsonElement Schema { get; init; }

    /// <summary>
    /// The media type's <c>encoding</c> map, which says how a multipart part is serialized and
    /// what media type it carries, or an undefined value when the document writes none.
    /// </summary>
    public JsonElement Encoding { get; init; }

    /// <summary>
    /// The JSON pointer that reaches <see cref="Schema"/>, so a <c>$defs</c> container beside it
    /// can be registered under the pointer the document writes to reach it.
    /// </summary>
    public string? SchemaPointer { get; init; }

    /// <summary>
    /// The C# model the loader registered an inline object body as, or <see langword="null"/> when
    /// the body is typed another way — a reference, a union, an array or raw JSON.
    /// </summary>
    public string? Model { get; set; }

    public BodyKind Kind => MediaTypes.KindOf(ContentType, Schema);

    public bool IsMultipart => Kind == BodyKind.Multipart;
}