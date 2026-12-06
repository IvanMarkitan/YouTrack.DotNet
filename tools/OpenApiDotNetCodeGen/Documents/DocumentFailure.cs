namespace OpenApiDotNetCodeGen;

/// <summary>
/// Why a document could not be read, as data rather than as a sentence: each case carries what it
/// needs — a key, a count, a line — and spells the message the run reports.
/// </summary>
public abstract record DocumentFailure : CodeGenFailure
{
    /// <summary>The line the run prints for this failure.</summary>
    public abstract override string Message { get; }

    /// <summary>The text parsed but was not an object, and a document is one.</summary>
    public sealed record NotJsonObject : DocumentFailure
    {
        public override string Message => "the document is not a JSON object.";
    }

    /// <summary>
    /// Neither representation parsed. <paramref name="Json"/> is the JSON parser's complaint when
    /// the text looked like JSON, so the message names both attempts.
    /// </summary>
    public sealed record NotYaml(string Where, string Yaml, string? Json) : DocumentFailure
    {
        public override string Message => Json is null
            ? $"the document is not valid YAML{Where}: {Yaml}"
            : $"the document is neither valid JSON nor valid YAML: {Json}; YAML{Where}: {Yaml}";
    }

    /// <summary>The text holds no YAML document at all.</summary>
    public sealed record Empty : DocumentFailure
    {
        public override string Message => "the document is empty.";
    }

    /// <summary>The text holds more documents than the one OpenAPI describes.</summary>
    public sealed record ManyDocuments(int Count) : DocumentFailure
    {
        public override string Message =>
            $"the document has {Count} YAML documents; OpenAPI expects one.";
    }

    /// <summary>The one YAML document is not a mapping, so it has no keys to read.</summary>
    public sealed record NotMapping : DocumentFailure
    {
        public override string Message => "the YAML document is not a mapping.";
    }

    /// <summary>A mapping key is a node rather than a scalar, so the object it would build has no name.</summary>
    public sealed record NonScalarKey : DocumentFailure
    {
        public override string Message => "a YAML mapping key is not a scalar.";
    }

    /// <summary>The same key is written twice in one mapping, which a JSON object cannot hold.</summary>
    public sealed record DuplicateKey(string Name) : DocumentFailure
    {
        public override string Message => $"duplicate mapping key '{Name}'.";
    }

    /// <summary>A node kind the reader has no JSON equivalent for.</summary>
    public sealed record UnsupportedNode(string Type) : DocumentFailure
    {
        public override string Message => $"YAML node '{Type}' is not supported.";
    }

    /// <summary>An explicit core tag fixes a type the scalar's text cannot represent.</summary>
    public sealed record InvalidTag(string Tag, string Value) : DocumentFailure
    {
        public override string Message => $"the YAML !!{Tag} tag does not accept the value '{Value}'.";
    }

    /// <summary>
    /// A reference names nothing in the document it points at. <paramref name="Reference"/> is the
    /// file and fragment together, so the message says which position was read.
    /// </summary>
    public sealed record UnresolvedReference(string Reference) : DocumentFailure
    {
        public override string Message => $"the reference '{Reference}' does not resolve.";
    }

    /// <summary>A reference names a file that is not there.</summary>
    public sealed record MissingDocument(string Reference, string Source) : DocumentFailure
    {
        public override string Message =>
            $"the reference '{Reference}' names '{Source}', which does not exist.";
    }

    /// <summary>A file a reference names is there, but it is not a document this loader can read.</summary>
    public sealed record UnreadableDocument(string Source, string Reason) : DocumentFailure
    {
        public override string Message => $"the document '{Source}' could not be read: {Reason}";
    }
}