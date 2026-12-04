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

    /// <summary>The C# type the value is passed as, without the nullability an optional part adds.</summary>
    public required string Type { get; init; }

    /// <summary>
    /// True when the schema's <c>required</c> list names the part. A file part is always required,
    /// because the request carries a stream only when the caller supplies one.
    /// </summary>
    public bool Required { get; init; }
}