using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The long parameter defaults the generated signatures carry, hoisted out of the signatures and
/// named once for the whole document, in a file of their own. A generated signature otherwise
/// repeats a several-hundred-character field list on every operation, which buries the arguments the
/// caller actually chooses.
/// </summary>
internal static class ParameterDefaults
{
    /// <summary>
    /// The length above which a default is hoisted. A short value stays inline, because a signature
    /// that reads <c>= 10</c> is clearer than one that names a constant.
    /// </summary>
    internal const int Length = 60;

    /// <summary>The name of the shared class the constants are declared in.</summary>
    internal const string ClassName = "ParameterDefaults";

    /// <summary>One hoisted default and the constant it is declared as.</summary>
    internal sealed record Declaration(string Name, string Expression);

    /// <summary>
    /// Names every long default the document's operations carry, in document order. A constant is
    /// named after the resource group and the parameter, so a signature reads
    /// <c>ParameterDefaults.IssuesFields</c>; one value is one constant, so two operations defaulting
    /// to the same field list share it, while a second distinct value of the same parameter in the
    /// same group is declared as <c>IssuesFields2</c>.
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
                    name = Unique(
                        Naming.Pascal(EndpointNaming.Group(operation)) +
                        Naming.Pascal(parameter.Name.TrimStart('@')),
                        taken);
                    byExpression[expression] = name;
                    declarations.Add(new Declaration(name, expression));
                }

                names[parameter] = name;
            }
        }

        return (names, declarations);
    }

    /// <summary>
    /// Writes the shared constants file, or nothing when the document hoists no default. It lands
    /// beside the other shared declarations, so no slice file declares a second type.
    /// </summary>
    public static void Emit(
        string directory,
        CodeGenSettings settings,
        IReadOnlyList<Declaration> declarations)
    {
        if (declarations.Count == 0)
        {
            return;
        }

        var writer = new CodeWriter();
        writer.Line("/// <summary>The long parameter defaults the generated signatures carry.</summary>");
        writer.Open($"internal static class {ClassName}");
        foreach (var declaration in declarations)
        {
            writer.Line($"internal const string {declaration.Name} = {declaration.Expression};");
        }

        writer.Close();
        GeneratedFile.Write(
            writer,
            Path.Combine(directory, "Shared", settings.FileName(ClassName)),
            settings.Namespace);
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