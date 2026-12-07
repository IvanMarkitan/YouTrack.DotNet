using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// One header a selected response declares: the name it is sent under and the schema that types its
/// value. The loader follows a header's <c>$ref</c> into <c>components.headers</c> before reading it,
/// so a shared header is typed the way an inline one is.
/// </summary>
internal sealed record HeaderInfo
{
    /// <summary>The name the server sends the header under, as the document spells it.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The header's value schema, with a schema <c>$ref</c> followed to the shape it names. A header
    /// declared with <c>content</c> instead names a representation of the whole value, so the schema
    /// read is the one its selected media type carries.
    /// </summary>
    public JsonElement Schema { get; init; }

    /// <summary>
    /// True when the value is a serialized representation rather than a plain value — a header the
    /// document declares with <c>content</c> under a JSON media type. Its text is read as JSON, so an
    /// array arrives as one array rather than a comma-separated list.
    /// </summary>
    public bool Serialized { get; init; }

    /// <summary>
    /// True when the document says the server always sends the header. A required header is read
    /// straight from the envelope's map; an optional one stays null when the server omits it.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>The document's own prose for the header, or <see langword="null"/> when it writes none.</summary>
    public string? Description { get; init; }

    public bool Equals(HeaderInfo? other) =>
        other is not null &&
        Name == other.Name &&
        Serialized == other.Serialized &&
        Required == other.Required &&
        Description == other.Description &&
        NodeEquality.SameSchema(Schema, other.Schema);

    public override int GetHashCode() =>
        NodeEquality.Combine(Name.GetHashCode(), NodeEquality.HashSchema(Schema));
}