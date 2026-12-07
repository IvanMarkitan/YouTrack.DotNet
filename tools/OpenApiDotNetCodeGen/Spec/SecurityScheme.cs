namespace OpenApiDotNetCodeGen;

/// <summary>How the credential of a security scheme reaches a request.</summary>
internal enum SecurityKind
{
    /// <summary>An <c>Authorization: Bearer</c> token, which the client's token constructor sends.</summary>
    Bearer,

    /// <summary>A user and password sent as an <c>Authorization: Basic</c> header.</summary>
    Basic,

    /// <summary>An API key in a named request header.</summary>
    HeaderKey,

    /// <summary>An API key in a named query parameter.</summary>
    QueryKey,

    /// <summary>An API key in a named cookie.</summary>
    CookieKey,

    /// <summary>
    /// A <c>mutualTLS</c> scheme: the client certificate the transport presents, which no request
    /// header carries, so the scaffolded registration holds it rather than the client.
    /// </summary>
    ClientCertificate,

    /// <summary>A scheme no generated client can carry.</summary>
    Unsupported,
}

/// <summary>
/// One entry of <c>components.securitySchemes</c>: the shape the document names, never the secret
/// it carries. The kind decides whether the client can send the credential at all, and where; the
/// rest of the entry is kept as the document stated it, so an OAuth flow's endpoints and scopes, a
/// bearer format, an OpenID Connect discovery document and a deprecation stay readable even though
/// the request that uses them carries the same header a bearer token does.
/// </summary>
internal sealed record SecurityScheme
{
    public required string Name { get; init; }

    /// <summary>The scheme's <c>type</c>: <c>http</c>, <c>apiKey</c>, <c>oauth2</c>, <c>openIdConnect</c> or <c>mutualTLS</c>.</summary>
    public required string Type { get; init; }

    /// <summary>The <c>scheme</c> of an <c>http</c> scheme, such as <c>bearer</c> or <c>basic</c>.</summary>
    public string? HttpScheme { get; init; }

    /// <summary>The location of an <c>apiKey</c> scheme: <c>header</c>, <c>query</c> or <c>cookie</c>.</summary>
    public string? Location { get; init; }

    /// <summary>The name an <c>apiKey</c> scheme sends under, such as <c>X-Api-Key</c>.</summary>
    public string? ParameterName { get; init; }

    /// <summary>The <c>bearerFormat</c> an <c>http</c> scheme names, such as a token's shape or issuer.</summary>
    public string? BearerFormat { get; init; }

    /// <summary>The discovery document an <c>openIdConnect</c> scheme names.</summary>
    public string? OpenIdConnectUrl { get; init; }

    /// <summary>Whether the document marks the scheme <c>deprecated</c>, the keyword 3.2 adds.</summary>
    public bool Deprecated { get; init; }

    /// <summary>The flows an <c>oauth2</c> scheme states, in the order the document writes them.</summary>
    public IReadOnlyList<SecurityFlow> Flows { get; init; } = [];

    /// <summary>
    /// Where the credential goes, or <see cref="SecurityKind.Unsupported"/> when the type, the
    /// <c>http</c> scheme or the <c>apiKey</c> location is one no client carries. An OAuth 2.0 or
    /// OpenID Connect scheme is a bearer token: the document describes how a caller obtains one,
    /// which is the caller's business, while the request carries the same header. A <c>mutualTLS</c>
    /// scheme is the client certificate the handler presents, so it is carried by the transport
    /// instead of by a value the client sends.
    /// </summary>
    public SecurityKind Kind =>
        Type.ToLowerInvariant() switch
        {
            "http" when Is("bearer") => SecurityKind.Bearer,
            "http" when Is("basic") => SecurityKind.Basic,
            "oauth2" or "openidconnect" => SecurityKind.Bearer,
            "mutualtls" => SecurityKind.ClientCertificate,
            "apikey" when ParameterName is { Length: > 0 } => Location switch
            {
                "header" => SecurityKind.HeaderKey,
                "query" => SecurityKind.QueryKey,
                "cookie" => SecurityKind.CookieKey,
                _ => SecurityKind.Unsupported,
            },
            _ => SecurityKind.Unsupported,
        };

    /// <summary>The scheme as a warning names it: <c>http basic</c>, <c>apiKey in header 'X-Key'</c>.</summary>
    public string Description =>
        Type.ToLowerInvariant() switch
        {
            "http" => HttpScheme is { Length: > 0 } scheme ? $"http {scheme}" : "http",
            "apikey" => Location is { Length: > 0 } location &&
                ParameterName is { Length: > 0 } parameter
                    ? $"apiKey in {location} '{parameter}'"
                    : "apiKey",
            _ => Type is { Length: > 0 } ? Type : "an unknown type",
        };

    public bool Equals(SecurityScheme? other) =>
        other is not null &&
        Name == other.Name &&
        Type == other.Type &&
        HttpScheme == other.HttpScheme &&
        Location == other.Location &&
        ParameterName == other.ParameterName &&
        BearerFormat == other.BearerFormat &&
        OpenIdConnectUrl == other.OpenIdConnectUrl &&
        Deprecated == other.Deprecated &&
        NodeEquality.SameSequence(Flows, other.Flows);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            NodeEquality.Combine(Name.GetHashCode(), Type.GetHashCode()),
            NodeEquality.HashSequence(Flows));

    private bool Is(string scheme) =>
        string.Equals(HttpScheme, scheme, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// One alternative of a <c>security</c> array: the schemes a request must carry together. The
/// array holds alternatives, so a request satisfies any one of them; the generated client declares
/// the credential of every scheme and sends the alternative its own index names, the first by
/// default.
/// </summary>
internal sealed record SecurityRequirement
{
    public IReadOnlyList<string> Schemes { get; init; } = [];

    public bool Equals(SecurityRequirement? other) =>
        other is not null && NodeEquality.SameSequence(Schemes, other.Schemes);

    public override int GetHashCode() => NodeEquality.HashSequence(Schemes);
}