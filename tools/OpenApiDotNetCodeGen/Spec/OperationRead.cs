using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// One operation being read: the list it joins, the node itself, the path and verb that name it,
/// the path-level parameters and description it inherits, and the document it is read against.
/// A callback delivery supplies its own <see cref="Location"/> — the pointer the document writes —
/// and the <see cref="Followed"/> references, so a callback whose chain returns to one already read
/// stops instead of nesting until the stack runs out.
/// </summary>
internal sealed record OperationRead
{
    /// <summary>The document's own list, or the private one a callback collects its deliveries in.</summary>
    public required List<OperationInfo> Operations { get; init; }

    public required JsonElement Operation { get; init; }

    public required string Verb { get; init; }

    /// <summary>The route the operation answers: a document path, or a callback's expression.</summary>
    public required string Path { get; init; }

    public required List<ParameterInfo> PathLevel { get; init; }

    public JsonElement Root { get; init; }

    public string? PathDescription { get; init; }

    /// <summary>
    /// The path item the operation is written under, so a <c>servers</c> entry it declares is
    /// inherited. Undefined for a callback delivery, which is not a route the client calls.
    /// </summary>
    public JsonElement PathItem { get; init; }

    /// <summary>
    /// The document's own base URL, which the path item's or operation's <c>servers</c> entry
    /// resolves a relative URL against.
    /// </summary>
    public string? DocumentBaseUrl { get; init; }

    /// <summary>The JSON pointer that reaches the operation, when the document writes one.</summary>
    public string? Location { get; init; }

    /// <summary>The callback references already read on the way here.</summary>
    public HashSet<string>? Followed { get; init; }
}