namespace OpenApiDotNetCodeGen;

/// <summary>
/// The C# type a schema position is written as, closed to the five shapes a position can take so
/// that a consumer switches over the cases instead of reading a flag or rebuilding the name. The
/// loader keeps a schema as the JSON the document spelled, so <see cref="SchemaTyper"/> decides
/// which case a property, a body or a response is from that shape and the models around it.
/// </summary>
internal abstract record CsType
{
    private CsType()
    {
    }

    /// <summary>
    /// The type as written in a signature or a member, without the <c>?</c> an optional position
    /// adds.
    /// </summary>
    public abstract string Text { get; }

    /// <summary>A shape no model or keyword carries, so the position keeps the document's raw JSON.</summary>
    public static CsType Raw { get; } = new RawJson();

    /// <summary>A model's class, named the way the file that carries it names it.</summary>
    public sealed record Model(string Name) : CsType
    {
        public override string Text => Name;
    }

    /// <summary>
    /// One of the C# types a schema's scalar <c>type</c>, <c>format</c> or content keywords write.
    /// </summary>
    public sealed record Scalar(ScalarKind Kind) : CsType
    {
        public override string Text => Kind switch
        {
            ScalarKind.String => "string",
            ScalarKind.Bool => "bool",
            ScalarKind.Int => "int",
            ScalarKind.Long => "long",
            ScalarKind.Double => "double",
            ScalarKind.Bytes => "byte[]",
            ScalarKind.Stream => "Stream",
            // Reached only by casting a value the typer never produces; raw JSON is what an
            // unnameable shape already becomes there.
            _ => "JsonElement",
        };
    }

    /// <summary>An array position: its item's type, and whether that item may be null.</summary>
    public sealed record List(CsType Element, bool ElementMayBeNull) : CsType
    {
        /// <summary>The item as written, with the <c>?</c> an item that may be null carries.</summary>
        public string ElementText => ElementMayBeNull ? Element.Text + "?" : Element.Text;

        public override string Text => $"List<{ElementText}>";
    }

    /// <summary>A map position: the type every key's value carries, and whether that value may be null.</summary>
    public sealed record Map(CsType Value, bool ValueMayBeNull) : CsType
    {
        public override string Text =>
            $"Dictionary<string, {Value.Text}{(ValueMayBeNull ? "?" : string.Empty)}>";
    }

    /// <summary>The document's raw JSON, which no model, keyword or collection carries.</summary>
    public sealed record RawJson : CsType
    {
        public override string Text => "JsonElement";
    }

    /// <summary>The scalar keywords a schema writes, each naming the C# type it becomes.</summary>
    public enum ScalarKind
    {
        String,
        Bool,
        Int,
        Long,
        Double,

        /// <summary>The bytes a string with <c>contentEncoding: base64</c> encodes.</summary>
        Bytes,

        /// <summary>The content a string whose <c>contentMediaType</c> is binary carries.</summary>
        Stream,
    }

    /// <summary>
    /// True for the two scalar kinds that carry raw bytes rather than a value the serializer writes,
    /// so a position holding one is read or written as content and has no JSON metadata.
    /// </summary>
    public static bool IsBytes(CsType type) =>
        type is Scalar { Kind: ScalarKind.Bytes or ScalarKind.Stream };
}