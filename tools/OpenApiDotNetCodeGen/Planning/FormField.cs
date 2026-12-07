namespace OpenApiDotNetCodeGen;

/// <summary>
/// How one field of an <c>application/x-www-form-urlencoded</c> body is written, read from the
/// media type's <c>encoding</c> entry of the same name. A field the document leaves alone is
/// written the way the form serialization writes it.
/// </summary>
internal sealed record FormField(string Name)
{
    /// <summary>
    /// The field's <c>style</c>: <c>form</c>, <c>spaceDelimited</c>, <c>pipeDelimited</c> or
    /// <c>deepObject</c>, matching the values the document may name.
    /// </summary>
    public string Style { get; init; } = "form";

    /// <summary>
    /// The field's <c>explode</c>, or <see langword="null"/> when the document leaves it out: the
    /// form style then explodes into one pair per entry and every other style joins them.
    /// </summary>
    public bool? Explode { get; init; }

    /// <summary>True when the field's value keeps the RFC 3986 reserved characters literal.</summary>
    public bool AllowReserved { get; init; }
}