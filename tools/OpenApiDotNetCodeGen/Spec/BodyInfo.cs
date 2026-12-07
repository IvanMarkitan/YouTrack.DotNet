using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed record BodyInfo
{
    public required string ContentType { get; init; }

    /// <summary>
    /// Every media type the body's content map declares, in document order, so a host can compare a
    /// delivery's <c>Content-Type</c> to all of them rather than only to the one the generator read.
    /// </summary>
    public IReadOnlyList<string> ContentTypes { get; init; } = [];

    /// <summary>
    /// True when the document's <c>requestBody</c> writes <c>required: true</c>. The specification
    /// makes an absent keyword mean optional, so only a literal true makes the argument required.
    /// </summary>
    public bool Required { get; init; }

    public required JsonElement Schema { get; init; }

    /// <summary>
    /// The media type's <c>itemSchema</c>: the schema of one entry when the representation carries
    /// a sequence of values rather than a single one, or an undefined value when it declares none.
    /// </summary>
    public JsonElement ItemSchema { get; init; }

    /// <summary>
    /// The media type's <c>prefixEncoding</c>: one encoding for each entry written together before
    /// the entries the item encoding describes, or an undefined value when the document writes none.
    /// </summary>
    public JsonElement PrefixEncoding { get; init; }

    /// <summary>
    /// The media type's <c>itemEncoding</c>: how each remaining entry of a sequence is written, or
    /// an undefined value when the document writes none.
    /// </summary>
    public JsonElement ItemEncoding { get; init; }

    /// <summary>
    /// The media type's <c>encoding</c> map, which says how a multipart part is serialized and
    /// what media type it carries, or an undefined value when the document writes none.
    /// </summary>
    public JsonElement Encoding { get; init; }

    /// <summary>
    /// The example the selected media type writes, as one line of XML-escaped JSON, or
    /// <see langword="null"/> when it writes none.
    /// </summary>
    public string? Example { get; init; }

    /// <summary>
    /// The JSON pointer that reaches <see cref="Schema"/>, so a <c>$defs</c> container beside it
    /// can be registered under the pointer the document writes to reach it.
    /// </summary>
    public string? SchemaPointer { get; init; }

    /// <summary>
    /// The C# model the loader registered an inline object body as, or <see langword="null"/> when
    /// the body is typed another way — a reference, a union, an array or raw JSON.
    /// </summary>
    public string? Model { get; init; }

    public BodyKind Kind => MediaTypes.KindOf(ContentType, Schema);

    public bool IsMultipart => Kind == BodyKind.Multipart;

    /// <summary>
    /// True when the media type describes a sequence by its entries: it declares an
    /// <c>itemSchema</c> and no whole-value <c>schema</c>, which would otherwise already describe
    /// the value the entries make up.
    /// </summary>
    public bool IsSequence =>
        Schema.ValueKind == JsonValueKind.Undefined &&
        ItemSchema.ValueKind == JsonValueKind.Object;

    public bool Equals(BodyInfo? other) =>
        other is not null &&
        ContentType == other.ContentType &&
        NodeEquality.SameSequence(ContentTypes, other.ContentTypes) &&
        Required == other.Required &&
        SchemaPointer == other.SchemaPointer &&
        Example == other.Example &&
        Model == other.Model &&
        NodeEquality.SameSchema(Schema, other.Schema) &&
        NodeEquality.SameSchema(ItemSchema, other.ItemSchema) &&
        NodeEquality.SameSchema(PrefixEncoding, other.PrefixEncoding) &&
        NodeEquality.SameSchema(ItemEncoding, other.ItemEncoding) &&
        NodeEquality.SameSchema(Encoding, other.Encoding);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            ContentType.GetHashCode(),
            NodeEquality.Combine(
                NodeEquality.HashSequence(ContentTypes),
                NodeEquality.Combine(
                    NodeEquality.HashSchema(Schema),
                    NodeEquality.Combine(
                        NodeEquality.HashSchema(ItemSchema),
                        NodeEquality.Combine(
                            NodeEquality.HashSchema(Encoding),
                            NodeEquality.Combine(
                                NodeEquality.HashSchema(PrefixEncoding),
                                NodeEquality.HashSchema(ItemEncoding)))))));
}