using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The name a record the generator synthesizes takes beside the models a document declares. A
/// response's headers record, an operation's callback routes and its response links are all named
/// after the method that produces them, so a schema already carrying that name keeps it and the
/// synthesized one takes a numbered suffix instead — the same rule the loader applies to an inline
/// model.
/// </summary>
internal static class GeneratedTypeName
{
    /// <summary>The method name without its <c>Async</c> ending, which is what a record is named after.</summary>
    internal static string Stem(string methodName)
    {
        const string ending = "Async";
        return methodName.EndsWith(ending, StringComparison.Ordinal)
            ? methodName[..^ending.Length]
            : methodName;
    }

    /// <summary>The first name made from <paramref name="stem"/> and <paramref name="suffix"/> that no model already takes.</summary>
    internal static string Take(string stem, string suffix, DocumentPlan source)
    {
        var used = new HashSet<string>(
            source.Schemas.Select(static schema => Naming.Pascal(schema.Name)),
            StringComparer.Ordinal);
        var candidate = stem + suffix;
        for (var number = 2; !used.Add(candidate); number++)
        {
            candidate = stem + number.ToString(CultureInfo.InvariantCulture) + suffix;
        }

        return candidate;
    }
}