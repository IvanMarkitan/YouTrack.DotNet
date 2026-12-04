namespace OpenApiDotNetCodeGen;

internal sealed class OperationInfo
{
    public required string Path { get; init; }

    /// <summary>The fixed method key (<c>get</c>), or the key from <c>additionalOperations</c>.</summary>
    public required string Verb { get; init; }

    public string? Summary { get; init; }

    /// <summary>The operation's <c>tags</c> in document order; the first names its feature group.</summary>
    public List<string> Tags { get; init; } = [];

    /// <summary>True when the operation itself is marked <c>deprecated</c>.</summary>
    public bool Deprecated { get; init; }

    public List<ParameterInfo> PathParameters { get; } = [];

    public List<ParameterInfo> QueryParameters { get; } = [];

    public List<ParameterInfo> HeaderParameters { get; } = [];

    public List<ParameterInfo> CookieParameters { get; } = [];

    /// <summary>The single 3.2 <c>querystring</c> parameter, which replaces individual query parameters.</summary>
    public ParameterInfo? QueryStringParameter { get; set; }

    public BodyInfo? Body { get; init; }

    public ResponseInfo Response { get; init; } = ResponseInfo.None;

    /// <summary>
    /// The alternatives the operation accepts, in document order: its own <c>security</c> when it
    /// writes one, and the document's root <c>security</c> otherwise. An empty list means the
    /// operation asks for no credential — either the document declares none or the operation opted
    /// out with <c>security: []</c>.
    /// </summary>
    public List<SecurityRequirement> Security { get; init; } = [];
}