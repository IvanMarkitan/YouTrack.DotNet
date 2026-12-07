using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Everything emission reads about the document, settled before the emit stage runs: the
/// operations, the schemas, and the class each reference is typed as. No emitter sees the loader's
/// mutable <see cref="Spec"/>, so a decision that needs the document is made here rather than
/// halfway through writing a file.
/// </summary>
/// <remarks>
/// The plan is also where an unresolved reference is recorded. The loader answers the ones it met
/// while it built the schemas, so a plan starts from that list and keeps writing to a log of its
/// own, and the run reports one list whichever stage noticed the reference.
/// </remarks>
internal sealed class DocumentPlan
{
    private readonly IReadOnlyDictionary<string, SchemaInfo> _byPointer;
    private readonly ISet<string> _untyped;
    private readonly UnionCarrier _unions;
    private readonly ScalarRoots _scalarRoots;

    private DocumentPlan(Spec spec, ISet<string> untyped, ModelDirection? direction)
    {
        Operations = spec.Operations;
        Webhooks = spec.Webhooks;
        Tags = spec.Tags;
        Schemas = spec.Schemas;
        ByName = spec.ByName;
        _byPointer = spec.ByPointer;
        _untyped = untyped;
        _unions = UnionCarrier.Of(spec.Schemas);
        _scalarRoots = ScalarRoots.Of(spec.Schemas);
        Direction = direction ?? ModelDirection.From(spec, untyped);
        Shapes = ModelShapes.From(spec, Direction);
        Components = ComponentsOf(spec.Document.RootElement);
        Root = spec.Document.RootElement;
        Defaults = ParameterDefaults.For(spec.Operations, spec.Tags);
    }

    /// <summary>
    /// Reads the loader's answer as the plan emission takes, reporting an unresolved reference into
    /// <paramref name="untyped"/> when a caller shares one log across stages, and into a fresh log
    /// seeded with what the load met otherwise. <paramref name="direction"/> is the one the run
    /// already settled; a plan of its own reads it again when a caller has none.
    /// </summary>
    public static DocumentPlan From(Spec spec, ISet<string>? untyped = null, ModelDirection? direction = null) =>
        new(
            spec,
            untyped ?? new HashSet<string>(spec.UntypedReferences, StringComparer.Ordinal),
            direction);

    public IReadOnlyList<OperationInfo> Operations { get; }

    /// <summary>
    /// The webhooks the document declares, each with the operation the server sends. They are kept
    /// apart from <see cref="Operations"/>: a webhook names no method, only a receiver and the
    /// payload it reads.
    /// </summary>
    public IReadOnlyList<WebhookInfo> Webhooks { get; }

    /// <summary>
    /// The root <c>tags</c> array as the loader read it: the hierarchy a group is named through,
    /// so a child tag's operations are grouped beneath the tag it names as its parent.
    /// </summary>
    public IReadOnlyList<TagInfo> Tags { get; }

    public IReadOnlyList<SchemaInfo> Schemas { get; }

    public IReadOnlyDictionary<string, SchemaInfo> ByName { get; }

    /// <summary>
    /// The side of the wire every operation root is used in, settled before the shapes are read: a
    /// model named as a body and as a response has two of them.
    /// </summary>
    public ModelDirection Direction { get; }

    /// <summary>
    /// The shape each model carries on each side of the wire, decided once here: the class a
    /// reference is typed as depends on the side, so the typer asks this rather than the index.
    /// </summary>
    public ModelShapes Shapes { get; }

    /// <summary>
    /// The <c>components.schemas</c> map exactly as the document wrote it, or
    /// <see cref="JsonValueKind.Undefined"/> when it declares none. The JSON Schema export copies
    /// keywords the loader never reads, so it starts from the written shape rather than the model.
    /// </summary>
    public JsonElement Components { get; }

    /// <summary>
    /// The document root as the loader read it, so an example that reaches
    /// <c>components.examples</c> through <c>$ref</c> can be resolved while a file is written.
    /// </summary>
    public JsonElement Root { get; }

    /// <summary>
    /// The references that name no component schema, reported once the run has finished deciding
    /// how to type every position.
    /// </summary>
    public ISet<string> Untyped => _untyped;

    /// <summary>
    /// The long parameter defaults the document hoists, named once here so the signatures that read
    /// them and the file that declares them cannot disagree.
    /// </summary>
    public ParameterDefaults.Named Defaults { get; }

    public SchemaInfo? SchemaOf(string reference) => SchemaIndex.Of(ByName, _byPointer, reference);

    /// <summary>
    /// The C# type a reference names when no direction is asked for: the class the document
    /// declares, whichever shape it was written in.
    /// </summary>
    public string? TypeNameOf(string reference) => TypeNameOf(reference, side: null);

    /// <summary>
    /// The C# type a reference names on one side of the wire, or <see langword="null"/> when it names
    /// no class. A model both sides reach is typed as its request class in a request and as the class
    /// the document declares in a response; a model one side reaches is typed as the shape it is
    /// written in. A union component names no class of its own, so it is carried by the union type.
    /// </summary>
    public string? TypeNameOf(string reference, WireSide? side) =>
        SchemaIndex.TypeNameOf(ByName, _byPointer, reference, Untyped) is { } name
            ? Shapes.Type(name, side)
            : SchemaOf(reference) is { Root: SchemaRoot.Union }
                ? _unions.Note()
                : null;

    /// <summary>
    /// The C# type a failed method's <c>application/problem+json</c> body is read as, or
    /// <see langword="null"/> when the document declares none, describes one only as raw JSON, or
    /// has its operations name more than one class. The runtime answers one <c>ApiError</c> for the
    /// whole client, so a document whose operations write several different failure bodies keeps
    /// them in the raw <c>Content</c> rather than typing one and misreading the others — two inline
    /// copies of the one shape are two classes, and are declined the same way.
    /// </summary>
    /// <remarks>
    /// A method rather than a property because reading the name notes a union or an unresolved
    /// reference in the plan's log, which a caller reads once the run is done.
    /// </remarks>
    public string? ProblemType()
    {
        var types = Operations
            .Select(ProblemTypeOf)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return types.Count == 1 ? types[0] : null;
    }

    /// <summary>
    /// The type one operation's problem body is read as: the model an inline object became, or the
    /// class a reference names; null when the schema is raw JSON or none is declared.
    /// </summary>
    private string? ProblemTypeOf(OperationInfo operation) =>
        operation.Problem switch
        {
            null => null,
            { Model: { } model } => model,
            var problem => SchemaTypes.Reference(problem.Schema) is { } reference
                ? TypeNameOf(reference, WireSide.Response)
                : null,
        };

    /// <summary>
    /// The type a union with no discriminated base is carried by. Its name is settled here rather
    /// than by each position, so the properties that read it and the file that declares it agree.
    /// </summary>
    public UnionCarrier Unions => _unions;

    /// <summary>
    /// The component roots that write no class of their own, each carried by a type named after it
    /// once a position references it.
    /// </summary>
    public ScalarRoots ScalarRoots => _scalarRoots;

    /// <summary>
    /// The type a reference to a classless component root is typed as — the root's own name, noted
    /// so the file declaring it is written — or <see langword="null"/> when the root keeps its
    /// shape because its values are carried as content.
    /// </summary>
    public string? ScalarRootType(SchemaInfo root) => _scalarRoots.Note(root);

    /// <summary>The class a union is typed as when no direction is asked for.</summary>
    public string? UnionTypeName(JsonElement union) => UnionTypeName(union, side: null);

    /// <summary>
    /// The class a union is typed as on one side of the wire: the base its members share, or the
    /// document's own union type when they share none, so no union position is left as raw JSON.
    /// </summary>
    public string? UnionTypeName(JsonElement union, WireSide? side) =>
        SchemaIndex.UnionTypeName(ByName, _byPointer, union, Untyped) is { } name
            ? Shapes.Type(name, side)
            : SchemaTypes.IsUnion(union)
                ? _unions.Note()
                : null;

    public SchemaInfo? UnionBase(JsonElement union) =>
        SchemaIndex.UnionBase(ByName, _byPointer, union, Untyped);

    private static JsonElement ComponentsOf(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty("components", out var components) &&
        components.ValueKind == JsonValueKind.Object &&
        components.TryGetProperty("schemas", out var schemas) &&
        schemas.ValueKind == JsonValueKind.Object
            ? schemas
            : default;
}
