using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The long parameter defaults a slice's signatures carry, hoisted out of the signatures and named
/// once per file. A generated signature otherwise repeats a several-hundred-character field list on
/// every operation, which buries the arguments the caller actually chooses.
/// </summary>
internal static class ParameterDefaults
{
    /// <summary>
    /// The length above which a default is hoisted. A short value stays inline, because a signature
    /// that reads <c>= 10</c> is clearer than one that names a constant.
    /// </summary>
    internal const int Length = 60;

    /// <summary>The name of the file-local class the constants are declared in.</summary>
    internal const string ClassName = "ParameterDefaults";

    /// <summary>One hoisted default and the constant it is declared as.</summary>
    internal sealed record Declaration(string Name, string Expression);

    /// <summary>
    /// Names every long default the slice's operations carry, in document order. One value is one
    /// constant, so two operations defaulting to the same field list share it, while a second
    /// distinct value of the same parameter is declared as <c>Fields2</c>.
    /// </summary>
    public static (
        IReadOnlyDictionary<ParameterInfo, string> Names,
        IReadOnlyList<Declaration> Declarations) For(IEnumerable<OperationInfo> operations)
    {
        var names = new Dictionary<ParameterInfo, string>(ReferenceEqualityComparer.Instance);
        var declarations = new List<Declaration>();
        var byExpression = new Dictionary<string, string>(StringComparer.Ordinal);
        var taken = new HashSet<string>(StringComparer.Ordinal);

        foreach (var operation in operations)
        {
            foreach (var parameter in operation.QueryParameters
                .Concat(operation.HeaderParameters)
                .Concat(operation.CookieParameters))
            {
                if (parameter.Required ||
                    OperationPlan.DefaultExpression(parameter, OperationPlan.QueryKindOf(parameter))
                        is not { } expression ||
                    expression.Length <= Length)
                {
                    continue;
                }

                if (!byExpression.TryGetValue(expression, out var name))
                {
                    name = Unique(Naming.Pascal(parameter.Name.TrimStart('@')), taken);
                    byExpression[expression] = name;
                    declarations.Add(new Declaration(name, expression));
                }

                names[parameter] = name;
            }
        }

        return (names, declarations);
    }

    /// <summary>Writes the file-local class that holds the constants, or nothing when the slice has none.</summary>
    public static void Write(CodeWriter writer, IReadOnlyList<Declaration> declarations)
    {
        if (declarations.Count == 0)
        {
            return;
        }

        writer.Line();
        writer.Line("/// <summary>The long parameter defaults this file's signatures carry.</summary>");
        writer.Open($"file static class {ClassName}");
        foreach (var declaration in declarations)
        {
            writer.Line($"internal const string {declaration.Name} = {declaration.Expression};");
        }

        writer.Close();
    }

    private static string Unique(string stem, HashSet<string> taken)
    {
        if (taken.Add(stem))
        {
            return stem;
        }

        var index = 2;
        while (!taken.Add(stem + index.ToString(CultureInfo.InvariantCulture)))
        {
            index++;
        }

        return stem + index.ToString(CultureInfo.InvariantCulture);
    }
}