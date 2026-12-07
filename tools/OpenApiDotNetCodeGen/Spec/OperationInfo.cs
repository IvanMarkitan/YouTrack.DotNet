namespace OpenApiDotNetCodeGen;

internal sealed record OperationInfo
{
    public required string Path { get; init; }

    /// <summary>The fixed method key (<c>get</c>), or the key from <c>additionalOperations</c>.</summary>
    public required string Verb { get; init; }

    /// <summary>
    /// The document's <c>operationId</c> as written, or null when it writes none. The method name
    /// reads it, so a document that names its operations keeps those names.
    /// </summary>
    public string? OperationId { get; init; }

    public string? Summary { get; init; }

    /// <summary>
    /// The documentation URL the operation points a reader at: its own <c>externalDocs.url</c> when
    /// it writes one, the URL of the first tag it carries that writes one otherwise, and null when
    /// neither does. The loader settles it, so the emitter writes the answer without reading tags.
    /// </summary>
    public string? ExternalDocs { get; init; }

    /// <summary>The operation's <c>tags</c> in document order; the first names its feature group.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>True when the operation itself is marked <c>deprecated</c>.</summary>
    public bool Deprecated { get; init; }

    /// <summary>
    /// The base URL the operation's own <c>servers</c> entry names, or its path item's when the
    /// operation writes none; <see langword="null"/> when neither does, so the operation sends to
    /// <see cref="Spec.DefaultBaseUrl"/>. A relative entry is resolved against the document base,
    /// and an entry that cannot be used is left out rather than half-applied.
    /// </summary>
    public string? BaseUrl { get; init; }

    public IReadOnlyList<ParameterInfo> PathParameters { get; init; } = [];

    public IReadOnlyList<ParameterInfo> QueryParameters { get; init; } = [];

    public IReadOnlyList<ParameterInfo> HeaderParameters { get; init; } = [];

    public IReadOnlyList<ParameterInfo> CookieParameters { get; init; } = [];

    /// <summary>The single 3.2 <c>querystring</c> parameter, which replaces individual query parameters.</summary>
    public ParameterInfo? QueryStringParameter { get; init; }

    public BodyInfo? Body { get; init; }

    public ResponseInfo Response { get; init; } = ResponseInfo.None;

    /// <summary>
    /// The <c>application/problem+json</c> body one of the operation's responses declares, read
    /// apart from <see cref="Response"/> because that body usually sits on a 4xx or 5xx the method
    /// does not answer with. Null when no response declares one.
    /// </summary>
    public ProblemInfo? Problem { get; init; }

    /// <summary>
    /// The callbacks the operation declares, in document order: each names the runtime expression
    /// the server delivers to and the operation it sends. Empty when the operation declares none.
    /// A callback is read as an operation of its own, but not one the client calls, so it never
    /// takes a method of its own.
    /// </summary>
    public IReadOnlyList<CallbackInfo> Callbacks { get; init; } = [];

    /// <summary>
    /// The alternatives the operation accepts, in document order: its own <c>security</c> when it
    /// writes one, and the document's root <c>security</c> otherwise. An empty list means the
    /// operation asks for no credential — either the document declares none or the operation opted
    /// out with <c>security: []</c>.
    /// </summary>
    public IReadOnlyList<SecurityRequirement> Security { get; init; } = [];

    public bool Equals(OperationInfo? other) =>
        other is not null &&
        Path == other.Path &&
        Verb == other.Verb &&
        OperationId == other.OperationId &&
        Summary == other.Summary &&
        ExternalDocs == other.ExternalDocs &&
        Deprecated == other.Deprecated &&
        BaseUrl == other.BaseUrl &&
        NodeEquality.SameSequence(Tags, other.Tags) &&
        NodeEquality.SameSequence(PathParameters, other.PathParameters) &&
        NodeEquality.SameSequence(QueryParameters, other.QueryParameters) &&
        NodeEquality.SameSequence(HeaderParameters, other.HeaderParameters) &&
        NodeEquality.SameSequence(CookieParameters, other.CookieParameters) &&
        EqualityComparer<ParameterInfo>.Default.Equals(QueryStringParameter, other.QueryStringParameter) &&
        EqualityComparer<BodyInfo>.Default.Equals(Body, other.Body) &&
        Response.Equals(other.Response) &&
        EqualityComparer<ProblemInfo>.Default.Equals(Problem, other.Problem) &&
        NodeEquality.SameSequence(Callbacks, other.Callbacks) &&
        NodeEquality.SameSequence(Security, other.Security);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            Path.GetHashCode(),
            NodeEquality.Combine(Verb.GetHashCode(), NodeEquality.HashSequence(PathParameters)));
}