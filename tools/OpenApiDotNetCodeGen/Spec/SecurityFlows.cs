namespace OpenApiDotNetCodeGen;

/// <summary>
/// One <c>scopes</c> entry of an OAuth 2.0 flow: the name a request asks for and the document's
/// prose about what granting it allows. The name is the wire value, so it keeps the document's
/// spelling.
/// </summary>
internal sealed record SecurityScope
{
    public required string Name { get; init; }

    /// <summary>The scope's prose, which the document may leave out or leave empty.</summary>
    public string Description { get; init; } = string.Empty;

    public bool Equals(SecurityScope? other) =>
        other is not null &&
        Name == other.Name &&
        Description == other.Description;

    public override int GetHashCode() =>
        NodeEquality.Combine(Name.GetHashCode(), Description.GetHashCode());
}

/// <summary>
/// One <c>flows</c> entry of an <c>oauth2</c> scheme — <c>implicit</c>, <c>password</c>,
/// <c>clientCredentials</c>, <c>authorizationCode</c> or 3.2's <c>deviceAuthorization</c> — with the
/// endpoints a caller visits and the scopes the flow grants. The flow key keeps the document's
/// spelling because it is the name a reader recognises it by.
/// </summary>
internal sealed record SecurityFlow
{
    public required string Name { get; init; }

    /// <summary>Where the caller sends the user to grant access, when the flow names one.</summary>
    public string? AuthorizationUrl { get; init; }

    /// <summary>Where a device flow asks for the code a user enters, when the flow names one.</summary>
    public string? DeviceAuthorizationUrl { get; init; }

    /// <summary>Where the caller exchanges a grant for a token, when the flow names one.</summary>
    public string? TokenUrl { get; init; }

    /// <summary>Where the caller renews a token without the user, when the flow names one.</summary>
    public string? RefreshUrl { get; init; }

    /// <summary>The scopes the flow grants, in the order the document writes them.</summary>
    public IReadOnlyList<SecurityScope> Scopes { get; init; } = [];

    /// <summary>
    /// Whether the document states an endpoint or a scope here, so there is something a caller can
    /// read. A flow object that names none of them is dropped rather than described as empty.
    /// </summary>
    public bool HasDetails =>
        AuthorizationUrl is { Length: > 0 } ||
        DeviceAuthorizationUrl is { Length: > 0 } ||
        TokenUrl is { Length: > 0 } ||
        RefreshUrl is { Length: > 0 } ||
        Scopes.Count > 0;

    public bool Equals(SecurityFlow? other) =>
        other is not null &&
        Name == other.Name &&
        AuthorizationUrl == other.AuthorizationUrl &&
        DeviceAuthorizationUrl == other.DeviceAuthorizationUrl &&
        TokenUrl == other.TokenUrl &&
        RefreshUrl == other.RefreshUrl &&
        NodeEquality.SameSequence(Scopes, other.Scopes);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            NodeEquality.Combine(
                NodeEquality.Combine(Name.GetHashCode(), AuthorizationUrl?.GetHashCode() ?? 0),
                DeviceAuthorizationUrl?.GetHashCode() ?? 0),
            NodeEquality.HashSequence(Scopes));
}