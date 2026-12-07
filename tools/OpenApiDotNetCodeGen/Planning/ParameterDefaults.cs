using System.Globalization;
using System.Text.Json;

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
    /// Every hoisted default the document carries: the constant each parameter is named by, and the
    /// constants the shared file declares. Both are read from one pass, so a signature and the file
    /// it names can never disagree.
    /// </summary>
    internal sealed record Named(
        IReadOnlyDictionary<ParameterInfo, string> Names,
        IReadOnlyList<Declaration> Declarations);

    /// <summary>
    /// Names every long default the document's operations carry, in document order. A constant is
    /// named after what its value describes, so two operations sharing one field list share one
    /// constant whatever route or group each of them serves; a value two operations read differently
    /// falls back to the resource group of the first one, and a second value of the same parameter
    /// reads as <c>IssuesFields2</c>.
    /// </summary>
    public static Named For(IEnumerable<OperationInfo> operations, IEnumerable<TagInfo>? tags = null)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);

        // A grouped operation carries its defaults in the record, so a constant named here would be
        // declared and never read.
        var hoisted = operations
            .Where(static operation => !ParameterGroup.Applies(operation))
            .SelectMany(operation => operation.QueryParameters
                .Concat(operation.HeaderParameters)
                .Concat(operation.CookieParameters)
                .Where(static parameter => !parameter.Required)
                .Select(parameter => (
                    Operation: operation,
                    Parameter: parameter,
                    Expression: QueryTyping.DefaultExpression(parameter, QueryTyping.KindOf(parameter)))))
            .Where(static item => item.Expression is { } expression && expression.Length > Length)
            .Select(static item => (item.Operation, item.Parameter, Expression: item.Expression!))
            .ToList();

        var named = hoisted
            .GroupBy(static item => item.Expression, StringComparer.Ordinal)
            .Select(shared => (Name: Unique(Stem(shared, tags), taken), Items: shared.ToList()))
            .ToList();

        var names = named
            .SelectMany(static shared => shared.Items.Select(item => (Parameter: item.Parameter, shared.Name)))
            .ToDictionary(
                static item => item.Parameter,
                static item => item.Name,
                (IEqualityComparer<ParameterInfo>)ReferenceEqualityComparer.Instance);

        return new Named(
            names,
            named.Select(static shared => new Declaration(shared.Name, shared.Items[0].Expression)).ToList());
    }

    /// <summary>
    /// The stem a constant is named by: the element the response returns when every operation that
    /// shares the value returns the same one, so a field list an admin route and an issues route both
    /// default to reads <c>IssueFields</c> instead of taking the name of whichever group the document
    /// lists first. Otherwise the resource group of the first operation that carries it.
    /// </summary>
    private static string Stem(
        IGrouping<string, (OperationInfo Operation, ParameterInfo Parameter, string Expression)> users,
        IEnumerable<TagInfo>? tags)
    {
        var elements = users
            .Select(static user => ResponseElement(user.Operation.Response))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var first = users.First();
        var owner = elements.Count == 1 && elements[0] is { } only
            ? only
            : EndpointNaming.Group(first.Operation, tags);
        return Naming.Pascal(owner) + Naming.Pascal(first.Parameter.Name.TrimStart('@'));
    }

    /// <summary>
    /// The component a response returns, or the component its array items return, or
    /// <see langword="null"/> when the body is typed another way — a scalar, raw JSON or nothing.
    /// </summary>
    private static string? ResponseElement(ResponseInfo response)
    {
        if (response.Schema is not { ValueKind: JsonValueKind.Object } schema)
        {
            return null;
        }

        if (SchemaTypes.Reference(schema) is { } reference)
        {
            return ComponentName(reference);
        }

        return SchemaTypes.Name(schema) == "array" &&
            schema.TryGetProperty("items", out var items) &&
            SchemaTypes.Reference(items) is { } element
                ? ComponentName(element)
                : null;
    }

    /// <summary>The name a pointer ends with: <c>#/components/schemas/Issue</c> is <c>Issue</c>.</summary>
    private static string ComponentName(string reference) =>
        reference[(reference.LastIndexOf('/') + 1)..];

    /// <summary>
    /// Renders the shared constants file, or nothing when the document hoists no default. It lands
    /// beside the other shared declarations, so no slice file declares a second type.
    /// </summary>
    public static IReadOnlyList<GeneratedSource> Emit(
        string directory,
        CodeGenSettings settings,
        IReadOnlyList<Declaration> declarations)
    {
        if (declarations.Count == 0)
        {
            return [];
        }

        var writer = CodeWriter.Empty
            .WithLine("/// <summary>The long parameter defaults the generated signatures carry.</summary>")
            .WithBlock($"internal static class {ClassName}", body =>
            {
                foreach (var declaration in declarations)
                {
                    body = body.WithLine($"internal const string {declaration.Name} = {declaration.Expression};");
                }

                return body;
            });

        return
        [
            GeneratedFile.Render(
                writer,
                Path.Combine(directory, TreeFolders.Shared, settings.FileName(ClassName)),
                settings.Namespace),
        ];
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
