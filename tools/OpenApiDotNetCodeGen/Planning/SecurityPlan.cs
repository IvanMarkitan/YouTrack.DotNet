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

    private readonly Dictionary<string, SecurityScheme> _schemes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _properties = new(StringComparer.Ordinal);
    private readonly HashSet<string> _used = new(Reserved, StringComparer.Ordinal);

    private SecurityPlan()
    {
    }

    /// <summary>
    /// The schemes that become a property, in the order the operations first name them, so a
    /// re-export that only moves a path renames nothing.
    /// </summary>
    public List<SecurityScheme> Credentials { get; } = [];

    /// <summary>
    /// Reads the requirement every operation applies and collects what the client must declare.
    /// A name the document never declares, and a scheme whose shape no client carries, is reported
    /// once and then left to the caller.
    /// </summary>
    public static SecurityPlan For(Spec spec, ICollection<string>? warnings = null)
    {
        var plan = new SecurityPlan();
        var reported = new HashSet<string>(StringComparer.Ordinal);
        var alternativesReported = false;

        foreach (var operation in spec.Operations)
        {
            if (operation.Security.Count == 0)
            {
                continue;
            }

            if (!alternativesReported && operation.Security.Count > 1)
            {
                alternativesReported = true;
                warnings?.Add(
                    $"security offers {operation.Security.Count} alternatives at " +
                    $"{operation.Verb.ToUpperInvariant()} {operation.Path}; only the first is sent");
            }

            foreach (var name in operation.Security[0].Schemes)
            {
                if (!spec.SecuritySchemes.TryGetValue(name, out var scheme))
                {
                    if (reported.Add(name))
                    {
                        warnings?.Add(
                            $"security names '{name}', which components.securitySchemes does not declare; " +
                            "no credential is sent for it");
                    }

                    continue;
                }

                if (scheme.Kind == SecurityKind.Unsupported)
                {
                    if (reported.Add(name))
                    {
                        warnings?.Add(
                            $"security scheme '{name}' ({scheme.Description}) is not generated; " +
                            "no credential is sent for it");
                    }

                    continue;
                }

                plan.Add(scheme);
            }
        }

        return plan;
    }

    /// <summary>
    /// The carried schemes one operation sends. Only the first alternative is applied, and only a
    /// scheme the plan carries: a bearer scheme is left to the client's token constructor, and an
    /// unsupported one has already been reported.
    /// </summary>
    public IReadOnlyList<SecurityScheme> Applied(OperationInfo operation)
    {
        if (operation.Security.Count == 0)
        {
            return [];
        }

        var applied = new List<SecurityScheme>();
        foreach (var name in operation.Security[0].Schemes)
        {
            if (_schemes.TryGetValue(name, out var scheme) &&
                scheme.Kind != SecurityKind.Bearer &&
                scheme.Kind != SecurityKind.Unsupported)
            {
                applied.Add(scheme);
            }
        }

        return applied;
    }

    /// <summary>The property a scheme's credential is set through.</summary>
    public string Property(SecurityScheme scheme) => _properties[scheme.Name];

    private void Add(SecurityScheme scheme)
    {
        if (_schemes.ContainsKey(scheme.Name))
        {
            return;
        }

        _schemes[scheme.Name] = scheme;
        if (scheme.Kind == SecurityKind.Bearer)
        {
            return;
        }

        var stem = Naming.Pascal(scheme.Name);
        var candidate = stem;
        for (var suffix = 2; !_used.Add(candidate); suffix++)
        {
            candidate = stem + "_" + suffix;
        }

        _properties[scheme.Name] = candidate;
        Credentials.Add(scheme);
    }
}
