using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The credentials the generated client declares and the warnings for the schemes it cannot carry.
/// A document's <c>security</c> is a set of alternatives — a request satisfies any one — so the
/// client carries the schemes of every alternative and sends one alternative at a time, chosen by
/// the index the caller sets.
/// </summary>
/// <remarks>
/// An <c>http</c> bearer scheme, and an OAuth 2.0 or OpenID Connect scheme, needs no declaration:
/// the scaffolded client's token constructor already sets <c>Authorization: Bearer</c>, so a
/// property would only repeat it. A <c>mutualTLS</c> scheme needs none either, because its
/// credential is a client certificate the transport presents: it reaches the scaffolded
/// registration instead, which holds the primary handler's certificate slot. Every other carried
/// scheme becomes a settable property — the one place a caller can supply a secret without
/// rebuilding the client — which each operation naming the scheme reads, sending a <c>header</c> or
/// <c>cookie</c> key beside the request and a <c>query</c> key as one more query pair. A scheme only
/// some alternatives name is sent under those, so the index the client holds decides which
/// alternative a request satisfies.
/// </remarks>
internal sealed class SecurityPlan
{
    /// <summary>The names the client type already declares, so a scheme cannot shadow one.</summary>
    private static readonly string[] Reserved = ["DefaultBaseUrl", "Dispose", "SecurityAlternative"];

    private readonly IReadOnlyDictionary<string, SecurityScheme> _schemes;
    private readonly IReadOnlyDictionary<string, string> _properties;

    private SecurityPlan(
        IReadOnlyDictionary<string, SecurityScheme> schemes,
        IReadOnlyDictionary<string, string> properties,
        IReadOnlyList<SecurityScheme> credentials)
    {
        _schemes = schemes;
        _properties = properties;
        Credentials = credentials;
    }

    /// <summary>
    /// The schemes that become a property, in the order the operations first name them, so a
    /// re-export that only moves a path renames nothing.
    /// </summary>
    public IReadOnlyList<SecurityScheme> Credentials { get; }

    /// <summary>
    /// Every scheme the document's operations name, in the order an operation first names it,
    /// whether or not the client sends its credential, so the generated tree can state what the
    /// document says about it. A name the document never declares contributes nothing.
    /// </summary>
    public IReadOnlyList<SecurityScheme> Named { get; init; } = [];

    /// <summary>
    /// Whether the client carries an alternative index: some operation offers several alternatives
    /// and one of them names a carried scheme another omits, so the index changes what its requests
    /// send. Alternatives that all name the same schemes are one alternative in the emitted client,
    /// and an index over them would be a knob with no effect.
    /// </summary>
    public bool OffersAlternatives { get; init; }

    /// <summary>
    /// Whether an operation names a <c>mutualTLS</c> scheme, so a request under it can only be sent
    /// by a client whose handler presents a certificate. The scaffolded registration is the one
    /// place that holds the handler, so it takes the certificate only for such a document.
    /// </summary>
    public bool RequiresClientCertificate { get; init; }

    /// <summary>
    /// Reads every alternative the operations accept and collects what the client must declare.
    /// A name the document never declares, and a scheme whose shape no client carries, is reported
    /// once and then left to the caller.
    /// </summary>
    public static SecurityPlan For(Spec spec, List<string>? warnings = null)
    {
        var operations = spec.Operations
            .Where(static operation => operation.Security.Count > 0)
            .ToList();

        var named = operations
            .SelectMany(static operation => operation.Security)
            .SelectMany(static alternative => alternative.Schemes)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var declared = named
            .Select(name => spec.SecuritySchemes.GetValueOrDefault(name))
            .OfType<SecurityScheme>()
            .ToList();

        warnings?.AddRange(named
            .Select(name => spec.SecuritySchemes.TryGetValue(name, out var scheme)
                ? scheme.Kind == SecurityKind.Unsupported
                    ? $"security scheme '{name}' ({scheme.Description}) is not generated; " +
                        "no credential is sent for it"
                    : null
                : $"security names '{name}', which components.securitySchemes does not declare; " +
                    "no credential is sent for it")
            .OfType<string>());

        var carried = declared
            .Where(static scheme => scheme.Kind is not SecurityKind.Bearer
                and not SecurityKind.ClientCertificate
                and not SecurityKind.Unsupported)
            .DistinctBy(static scheme => scheme.Name, StringComparer.Ordinal)
            .Aggregate(
                (Schemes: new Dictionary<string, SecurityScheme>(StringComparer.Ordinal),
                 Properties: new Dictionary<string, string>(StringComparer.Ordinal),
                 Credentials: new List<SecurityScheme>(),
                 Used: new HashSet<string>(Reserved, StringComparer.Ordinal)),
                static (state, scheme) =>
                {
                    state.Schemes[scheme.Name] = scheme;
                    state.Properties[scheme.Name] = PropertyName(Naming.Pascal(scheme.Name), state.Used);
                    state.Credentials.Add(scheme);
                    return state;
                });

        return new SecurityPlan(carried.Schemes, carried.Properties, carried.Credentials)
        {
            Named = declared,
            OffersAlternatives = operations.Any(
                operation => Differs(operation, carried.Schemes)),
            RequiresClientCertificate = declared
                .Any(static scheme => scheme.Kind == SecurityKind.ClientCertificate),
        };
    }

    /// <summary>
    /// The carried schemes of every alternative one operation accepts, in document order, so the
    /// emitted request can send any of them. An alternative that names only a scheme another carrier
    /// owns — an <c>http</c> bearer, an OAuth 2.0 or OpenID Connect token, a <c>mutualTLS</c>
    /// certificate — or one no client carries, which has already been reported, reads as empty: a
    /// request under it sends no property.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<SecurityScheme>> Alternatives(OperationInfo operation) =>
        operation.Security
            .Select(alternative => (IReadOnlyList<SecurityScheme>)alternative.Schemes
                .Select(name => _schemes.GetValueOrDefault(name))
                .OfType<SecurityScheme>()
                .ToList())
            .ToList();

    /// <summary>The property a scheme's credential is set through.</summary>
    public string Property(SecurityScheme scheme) => _properties[scheme.Name];

    /// <summary>
    /// Whether one operation's alternatives send different credentials: a carried scheme one
    /// alternative names is missing from another.
    /// </summary>
    private static bool Differs(
        OperationInfo operation,
        IReadOnlyDictionary<string, SecurityScheme> schemes) =>
        operation.Security.Count > 1 &&
        operation.Security
            .SelectMany(static alternative => alternative.Schemes)
            .Where(schemes.ContainsKey)
            .Distinct(StringComparer.Ordinal)
            .Any(name => operation.Security.Any(
                alternative => !alternative.Schemes.Contains(name, StringComparer.Ordinal)));

    /// <summary>The first name the client does not already declare, numbered when it is taken.</summary>
    private static string PropertyName(string stem, HashSet<string> used)
    {
        if (used.Add(stem))
        {
            return stem;
        }

        var suffix = 2;
        while (!used.Add(stem + "_" + suffix.ToString(CultureInfo.InvariantCulture)))
        {
            suffix++;
        }

        return stem + "_" + suffix.ToString(CultureInfo.InvariantCulture);
    }
}