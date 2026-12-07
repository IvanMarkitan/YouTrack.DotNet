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

    private DocumentPlan(Spec spec, ISet<string> untyped)
    {
        Operations = spec.Operations;
        Schemas = spec.Schemas;
        ByName = spec.ByName;
        _byPointer = spec.ByPointer;
        _untyped = untyped;
        Components = ComponentsOf(spec.Document.RootElement);
        Defaults = ParameterDefaults.For(spec.Operations);
    }

    /// <summary>
    /// Reads the loader's answer as the plan emission takes, reporting an unresolved reference into
    /// <paramref name="untyped"/> when a caller shares one log across stages, and into a fresh log
    /// seeded with what the load met otherwise.
    /// </summary>
    public static DocumentPlan From(Spec spec, ISet<string>? untyped = null) =>
        new(spec, untyped ?? new HashSet<string>(spec.UntypedReferences, StringComparer.Ordinal));

    public IReadOnlyList<OperationInfo> Operations { get; }

    public IReadOnlyList<SchemaInfo> Schemas { get; }

    public IReadOnlyDictionary<string, SchemaInfo> ByName { get; }

    /// <summary>
    /// The <c>components.schemas</c> map exactly as the document wrote it, or
    /// <see cref="JsonValueKind.Undefined"/> when it declares none. The JSON Schema export copies
    /// keywords the loader never reads, so it starts from the written shape rather than the model.
    /// </summary>
    public JsonElement Components { get; }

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

    /// <summary>The C# type a reference names, or <see langword="null"/> when it names no class.</summary>
    public string? TypeNameOf(string reference) =>
        SchemaIndex.TypeNameOf(ByName, _byPointer, reference, Untyped);

    /// <summary>The class a union is typed as, or <see langword="null"/> when no class carries it.</summary>
    public string? UnionTypeName(JsonElement union) =>
        SchemaIndex.UnionTypeName(ByName, _byPointer, union, Untyped);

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
