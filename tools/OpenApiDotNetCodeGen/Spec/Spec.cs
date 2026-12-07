using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The document as a load settled it: the models, the operations and the base URL, each in one
/// canonical order. Every member is fixed when the value is built, so a stage that reads a
/// <see cref="Spec"/> cannot change what a later stage sees, and two loads of one document compare
/// equal.
/// </summary>
internal sealed record Spec
{
    /// <summary>
    /// Kept alive because every model keeps a reference into it. The document is the elements'
    /// backing store rather than part of the shape, so it is left out of equality.
    /// </summary>
    public required JsonDocument Document { get; init; }

    /// <summary>
    /// The base URL the document supplies, or <see langword="null"/> when it supplies none and the
    /// caller gave no fallback; the run then emits relative routes with no default base URL.
    /// </summary>
    public string? DefaultBaseUrl { get; init; }

    /// <summary>
    /// References the load itself met that name no component schema: a type position writes
    /// <c>JsonElement</c> for one, and a further <c>allOf</c> base is reported instead of inheriting
    /// what it names. A stage that types a position keeps a log of its own beside this settled list.
    /// </summary>
    public IReadOnlyCollection<string> UntypedReferences { get; init; } = [];

    /// <summary>
    /// The schema a local reference names, or <see langword="null"/> when it names none: a
    /// component schema by its name, and a <c>$defs</c> member by the pointer the document writes
    /// to reach it.
    /// </summary>
    public SchemaInfo? SchemaOf(string reference) =>
        SchemaIndex.Of(ByName, ByPointer, reference);

    /// <summary>
    /// The C# name the model a schema is registered by is written under, or the repaired name when
    /// the document declares no such schema: a stage that holds a name rather than the schema reads
    /// the same answer here that the emitter writes.
    /// </summary>
    public string TypeNameOf(string schemaName) =>
        ByName.GetValueOrDefault(schemaName) is { TypeName.Length: > 0 } schema
            ? schema.TypeName
            : Naming.Pascal(schemaName);

    public required IReadOnlyList<SchemaInfo> Schemas { get; init; }

    public required IReadOnlyDictionary<string, SchemaInfo> ByName { get; init; }

    /// <summary>The model a <c>$defs</c> member became, keyed by the pointer that reaches it.</summary>
    public required IReadOnlyDictionary<string, SchemaInfo> ByPointer { get; init; }

    /// <summary>
    /// The schemes <c>components.securitySchemes</c> declares, keyed by the name a
    /// <c>security</c> requirement reaches them by. A requirement that names another key names
    /// nothing the document declares.
    /// </summary>
    public required IReadOnlyDictionary<string, SecurityScheme> SecuritySchemes { get; init; }

    /// <summary>
    /// The root <c>tags</c> array, in name order: the hierarchy an operation's first tag is read
    /// through, so a child tag's operations are grouped beneath the tag it names as its parent. A
    /// document that declares no tags groups its operations by path alone.
    /// </summary>
    public IReadOnlyList<TagInfo> Tags { get; init; } = [];

    public required IReadOnlyList<OperationInfo> Operations { get; init; }

    /// <summary>
    /// The webhooks the document declares, in name order. A webhook is delivered by the server
    /// rather than called by the client, so it is kept apart from <see cref="Operations"/>: it
    /// names no method, and its request body is the payload a receiver reads.
    /// </summary>
    public IReadOnlyList<WebhookInfo> Webhooks { get; init; } = [];

    public bool Equals(Spec? other) =>
        other is not null &&
        DefaultBaseUrl == other.DefaultBaseUrl &&
        NodeEquality.SameSet(UntypedReferences, other.UntypedReferences) &&
        NodeEquality.SameSequence(Schemas, other.Schemas) &&
        NodeEquality.SameMap(ByName, other.ByName) &&
        NodeEquality.SameMap(ByPointer, other.ByPointer) &&
        NodeEquality.SameMap(SecuritySchemes, other.SecuritySchemes) &&
        NodeEquality.SameSequence(Tags, other.Tags) &&
        NodeEquality.SameSequence(Operations, other.Operations) &&
        NodeEquality.SameSequence(Webhooks, other.Webhooks);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            NodeEquality.HashSequence(Schemas),
            NodeEquality.Combine(
                NodeEquality.HashSequence(Operations),
                NodeEquality.Combine(
                    NodeEquality.HashSequence(Tags),
                    NodeEquality.Combine(
                        NodeEquality.HashSequence(Webhooks),
                        NodeEquality.HashMap(SecuritySchemes)))));
}