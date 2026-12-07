namespace OpenApiDotNetCodeGen;

/// <summary>How one part of a <c>multipart/form-data</c> body travels.</summary>
internal enum MultipartPartKind
{
    /// <summary>A <c>format: binary</c> property: a stream sent with a file name.</summary>
    File,

    /// <summary>A string property: a text field.</summary>
    Text,

    /// <summary>An integer or number property: a text field, formatted invariantly.</summary>
    Number,

    /// <summary>A boolean property: a text field holding <c>true</c> or <c>false</c>.</summary>
    Boolean,

    /// <summary>A model, an array, a map or a raw value: a part carrying JSON.</summary>
    Json,

    /// <summary>
    /// An array part: one part per entry — a scalar as text, a model or another named type as
    /// JSON — or one part when the part's encoding turns <c>explode</c> off: the entries
    /// comma-joined for a scalar, the whole array as one JSON value for a model.
    /// </summary>
    Many,
}

/// <summary>
/// One part of a multipart body: the wire name the document gives it, the C# parameter it is
/// passed as, and how the emitter writes it into the form.
/// </summary>
internal sealed class MultipartPart
{
    /// <summary>The part name the form is written under.</summary>
    public required string Name { get; init; }

    /// <summary>The parameter the part's value is passed as.</summary>
    public required string Parameter { get; init; }

    /// <summary>The parameter the file name is passed as, beside the stream of a file part.</summary>
    public string? FileNameParameter { get; init; }

    public required MultipartPartKind Kind { get; init; }

    /// <summary>How one entry of a <see cref="MultipartPartKind.Many"/> part travels.</summary>
    public MultipartPartKind ItemKind { get; init; }

    /// <summary>
    /// The media type the part's <c>encoding</c> declares, without parameters, or
    /// <see langword="null"/> when the document leaves it to the form.
    /// </summary>
    public string? MediaType { get; init; }

    /// <summary>
    /// True when a <see cref="MultipartPartKind.Many"/> part carries one part per entry, which is
    /// the form serialization's default; false when the encoding asks for one part — the entries
    /// comma-joined for a scalar, the whole array as one JSON value for anything else.
    /// </summary>
    public bool Explode { get; init; } = true;

    /// <summary>
    /// The headers the part's <c>encoding</c> declares, as the name the document gives one and the
    /// literal value it writes for it. A header the document types but never values has nothing to
    /// send, so it is absent here and lint says so.
    /// </summary>
    public IReadOnlyList<(string Name, string Value)> Headers { get; init; } = [];

    /// <summary>The C# type the value is passed as, without the nullability an optional part adds.</summary>
    public required string Type { get; init; }

    /// <summary>
    /// True when the request always carries the part: the body itself is required and the schema's
    /// <c>required</c> list names the part. A file part follows the body, since a request can only
    /// carry a stream the caller supplies.
    /// </summary>
    public bool Required { get; init; }
}