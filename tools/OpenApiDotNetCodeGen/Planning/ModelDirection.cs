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

    private readonly HashSet<string> _requests = new(StringComparer.Ordinal);
    private readonly HashSet<string> _responses = new(StringComparer.Ordinal);

    /// <summary>How many models a run writes to a direction folder instead of its domain folder.</summary>
    public int RelocatedModels { get; private set; }

    /// <summary>
    /// Reads the direction of every operation root in one pass and answers the settled value, so a
    /// caller never holds a direction that is only half read.
    /// </summary>
    public static ModelDirection From(Spec spec)
    {
        var direction = new ModelDirection();
        direction.Read(spec);
        return direction;
    }

    /// <summary>
    /// Reads the body and response root of every operation. Called once the document is loaded and
    /// before anything is emitted, because the folder policy asks this class while it writes.
    /// </summary>
    private void Read(Spec spec)
    {
        foreach (var operation in spec.Operations)
        {
            if (operation.Body is { } body)
            {
                Root(spec, body.Schema, body.Model, body.Kind, _requests);
            }

            if (operation.Response.Schema is { } schema)
            {
                var kind = MediaTypes.KindOf(operation.Response.ContentType, schema);
                Root(spec, schema, operation.Response.Model, kind, _responses);
            }
        }

        RelocatedModels = _requests.Count(name => !_responses.Contains(name)) +
            _responses.Count(name => !_requests.Contains(name));
    }

    /// <summary>
    /// The direction folder for a type name, or <see langword="null"/> when the model-domain policy
    /// keeps the model: a schema used both ways, or one no operation names at a root.
    /// </summary>
    public string? Folder(string name) =>
        _requests.Contains(name)
            ? (_responses.Contains(name) ? null : Requests)
            : (_responses.Contains(name) ? Responses : null);

    /// <summary>
    /// Records the class an operation root is typed as. A text, form or binary body carries no
    /// model, and a map or scalar root writes no class, so only a reference, a union base or a
    /// registered inline model is kept.
    /// </summary>
    private static void Root(
        Spec spec,
        JsonElement schema,
        string? model,
        BodyKind kind,
        HashSet<string> names)
    {
        if (kind != BodyKind.Json)
        {
            return;
        }

        if (SchemaTypes.Reference(schema) is { } reference)
        {
            if (spec.TypeNameOf(reference) is { } named)
            {
                names.Add(named);
            }

            return;
        }

        if (spec.UnionTypeName(schema) is { } union)
        {
            names.Add(union);
            return;
        }

        if (model is { })
        {
            names.Add(model);
        }
    }
}