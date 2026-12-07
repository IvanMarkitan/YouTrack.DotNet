using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The credentials the generated client declares and the warnings for the schemes it cannot carry.
/// A document's <c>security</c> is a set of alternatives — a request satisfies any one — so the
/// first alternative is the one the client sends, and every operation reads the schemes it names.
/// </summary>
/// <remarks>
/// An <c>http</c> bearer scheme, and an OAuth 2.0 or OpenID Connect scheme, needs no declaration:
/// the scaffolded client's token constructor already sets <c>Authorization: Bearer</c>, so a
/// property would only repeat it. Every other carried scheme becomes a settable property — the one
/// place a caller can supply a secret without rebuilding the client — which each operation naming
/// the scheme reads, sending a <c>header</c> or <c>cookie</c> key beside the request and a
/// <c>query</c> key as one more query pair.
/// </remarks>
internal sealed class SecurityPlan
{
    /// <summary>The names the client type already declares, so a scheme cannot shadow one.</summary>
    private static readonly string[] Reserved = ["DefaultBaseUrl", "Dispose"];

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
    /// Reads the requirement every operation applies and collects what the client must declare.
    /// A name the document never declares, and a scheme whose shape no client carries, is reported
    /// once and then left to the caller.
    /// </summary>
    public static SecurityPlan For(Spec spec, List<string>? warnings = null)
    {
        var operations = spec.Operations
            .Where(static operation => operation.Security.Count > 0)
            .ToList();
        if (operations.FirstOrDefault(static operation => operation.Security.Count > 1) is { } alternative)
        {
            warnings?.Add(
                $"security offers {alternative.Security.Count} alternatives at " +
                $"{alternative.Verb.ToUpperInvariant()} {alternative.Path}; only the first is sent");
        }

        var named = operations
            .SelectMany(static operation => operation.Security[0].Schemes)
            .Distinct(StringComparer.Ordinal)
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

        var carried = named
            .Select(name => spec.SecuritySchemes.GetValueOrDefault(name))
            .OfType<SecurityScheme>()
            .Where(static scheme => scheme.Kind is not SecurityKind.Bearer and not SecurityKind.Unsupported)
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

        return new SecurityPlan(carried.Schemes, carried.Properties, carried.Credentials);
    }

    /// <summary>
    /// The carried schemes one operation sends. Only the first alternative is applied, and only a
    /// scheme the plan carries: a bearer scheme is left to the client's token constructor, and an
    /// unsupported one has already been reported.
    /// </summary>
    public IReadOnlyList<SecurityScheme> Applied(OperationInfo operation) =>
        operation.Security.Count == 0
            ? []
            : operation.Security[0].Schemes
                .Select(name => _schemes.GetValueOrDefault(name))
                .OfType<SecurityScheme>()
                .Where(static scheme => scheme.Kind is not SecurityKind.Bearer and not SecurityKind.Unsupported)
                .ToList();

    /// <summary>The property a scheme's credential is set through.</summary>
    public string Property(SecurityScheme scheme) => _properties[scheme.Name];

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