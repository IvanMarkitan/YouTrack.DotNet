using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The direction a model is used in at an operation root: a schema the document names as a JSON
/// request body is written to <c>Models/Requests/</c> and one it names as a response to
/// <c>Models/Responses/</c>, so a reader of the tree can tell which side of the wire a class
/// belongs to. A schema used both ways keeps the folder the model-domain policy chose, because one
/// class serves both directions and two copies would be free to drift apart. Only a root moves: a
/// property type is reached from both directions far more often than not, so it keeps its domain
/// folder.
/// </summary>
internal sealed class ModelDirection
{
    /// <summary>The folder a body-only model is written to.</summary>
    public const string Requests = "Requests";

    /// <summary>The folder a response-only model is written to.</summary>
    public const string Responses = "Responses";

    private readonly HashSet<string> _requests;
    private readonly HashSet<string> _responses;

    private ModelDirection(HashSet<string> requests, HashSet<string> responses)
    {
        _requests = requests;
        _responses = responses;
        RelocatedModels = _requests.Count(name => !_responses.Contains(name)) +
            _responses.Count(name => !_requests.Contains(name));
    }

    /// <summary>How many models a run writes to a direction folder instead of its domain folder.</summary>
    public int RelocatedModels { get; }

    /// <summary>
    /// Reads the direction of every operation root in one pass and answers the settled value, so a
    /// caller never holds a direction that is only half read. A reference that names no schema is
    /// reported into <paramref name="untyped"/> when a caller shares one log across stages.
    /// </summary>
    public static ModelDirection From(Spec spec, ISet<string>? untyped = null)
    {
        var references = untyped ?? new HashSet<string>(spec.UntypedReferences, StringComparer.Ordinal);
        return new(RequestBodyNames(spec, references), ResponseBodyNames(spec, references));
    }

    /// <summary>
    /// The direction folder for a type name, or <see langword="null"/> when the model-domain policy
    /// keeps the model: a schema used both ways, or one no operation names at a root.
    /// </summary>
    public string? Folder(string name) =>
        _requests.Contains(name)
            ? (_responses.Contains(name) ? null : Requests)
            : (_responses.Contains(name) ? Responses : null);

    /// <summary>True when an operation names the model as a JSON request body at its root.</summary>
    public bool IsBody(string name) => _requests.Contains(name);

    /// <summary>True when an operation names the model as a response root.</summary>
    public bool IsResponse(string name) => _responses.Contains(name);

    private static HashSet<string> RequestBodyNames(Spec spec, ISet<string> untyped) =>
        new(
            spec.Operations
                // A callback operation has a requestBody too: the body the server sends to the
                // receiver is the request half of that operation, so its model is a request model.
                .SelectMany(static operation => operation.Callbacks
                    .Select(static callback => callback.Operation)
                    .Prepend(operation))
                // A webhook is delivered by the server, so its body is the payload a receiver reads
                // and belongs beside the requests whatever the model-domain policy chose.
                .Concat(spec.Webhooks.Select(static webhook => webhook.Operation))
                .Select(static operation => operation.Body)
                .OfType<BodyInfo>()
                .Select(body => Root(spec, untyped, body.Schema, body.Model, body.Kind))
                .OfType<string>(),
            StringComparer.Ordinal);

    private static HashSet<string> ResponseBodyNames(Spec spec, ISet<string> untyped) =>
        new(
            spec.Operations
                .Select(static operation => operation.Response)
                .Where(static response => response.Schema is not null)
                .Select(response => Root(
                    spec,
                    untyped,
                    response.Schema!.Value,
                    response.Model,
                    MediaTypes.KindOf(response.ContentType, response.Schema.Value)))
                .OfType<string>(),
            StringComparer.Ordinal);

    /// <summary>
    /// The class an operation root is typed as. A text, form or binary body carries no model, and a
    /// map or scalar root writes no class, so only a reference, a union base or a registered inline
    /// model is kept.
    /// </summary>
    private static string? Root(
        Spec spec,
        ISet<string> untyped,
        JsonElement schema,
        string? model,
        BodyKind kind) =>
        kind != BodyKind.Json
            ? null
            : SchemaTypes.Reference(schema) is { } reference
                ? SchemaIndex.TypeNameOf(spec.ByName, spec.ByPointer, reference, untyped)
                : SchemaIndex.UnionTypeName(spec.ByName, spec.ByPointer, schema, untyped) is { } union
                    ? union
                    : model;
}