using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The query and header parameters of one operation, carried as a record of their own once there
/// are enough of them for a flat signature to bury the arguments the caller chooses. Fewer than
/// <see cref="Threshold"/> stay direct arguments; a cookie parameter always does, because the
/// document's wording groups query and header parameters only.
/// </summary>
internal static class ParameterGroup
{
    /// <summary>The number of query and header parameters at which they become one record.</summary>
    internal const int Threshold = 4;

    /// <summary>The name the record takes in every signature that carries it.</summary>
    internal const string Argument = "parameters";

    /// <summary>True when the operation carries its query and header parameters in a record.</summary>
    internal static bool Applies(OperationInfo operation) =>
        operation.QueryParameters.Count + operation.HeaderParameters.Count >= Threshold;

    /// <summary>
    /// The record an operation's parameters are carried in: the method name without its
    /// <c>Async</c> ending, plus <c>Parameters</c>. A component schema already named that keeps its
    /// name, the way an inline model does, so the record takes a numeric suffix instead.
    /// </summary>
    internal static string TypeName(string methodName, DocumentPlan source)
    {
        const string ending = "Async";
        var stem = methodName.EndsWith(ending, StringComparison.Ordinal)
            ? methodName[..^ending.Length]
            : methodName;
        var candidate = stem + "Parameters";
        var used = new HashSet<string>(
            source.Schemas.Select(static schema => Naming.Pascal(schema.Name)),
            StringComparer.Ordinal);
        for (var suffix = 2; !used.Add(candidate); suffix++)
        {
            candidate = stem + suffix.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    /// <summary>
    /// The members a grouped operation's record declares, in document order: the property each
    /// parameter is read by, the type it is carried as, and the initializer an optional one keeps.
    /// A query and a header parameter of the same name would give one property, so the second takes
    /// an underscore, and a property named after its own record takes one too.
    /// </summary>
    internal static IReadOnlyList<Member> Members(OperationInfo operation, string recordName)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        return operation.QueryParameters
            .Concat(operation.HeaderParameters)
            .Select(parameter => ToMember(parameter, PropertyName(parameter.Name, recordName, used)))
            .ToList();
    }

    private static Member ToMember(ParameterInfo parameter, string property)
    {
        var kind = QueryTyping.KindOf(parameter);
        var type = QueryTyping.Type(kind);
        var required = parameter.Required && !parameter.Nullable;
        return new Member(
            parameter,
            property,
            required ? type.TrimEnd('?') : type,
            required,
            parameter.Required ? null : QueryTyping.Default(parameter, kind));
    }

    private static string PropertyName(string parameterName, string recordName, HashSet<string> used)
    {
        var property = Naming.Pascal(parameterName.TrimStart('@'));
        if (string.Equals(property, recordName, StringComparison.Ordinal))
        {
            property += "_";
        }

        while (!used.Add(property))
        {
            property += "_";
        }

        return property;
    }

    /// <summary>
    /// Renders one record per qualifying operation into the request models, and answers the files it
    /// rendered beside the names of the types they declare. The record is a request type the caller
    /// fills in, so it lands beside the inline request bodies whatever the model-domain policy chose
    /// for the schemas.
    /// </summary>
    internal static (IReadOnlyList<GeneratedSource> Sources, IReadOnlyList<string> Names) Emit(
        DocumentPlan source,
        string directory,
        IReadOnlyDictionary<OperationInfo, string> names,
        CodeGenSettings settings)
    {
        var rendered = source.Operations
            .Where(Applies)
            .Select(operation =>
            {
                var name = TypeName(names[operation], source);
                var writer = CodeWriter.Empty
                    .WithLine(
                        $"/// <summary>The query and header parameters of " +
                        $"<c>{Naming.Xml(operation.Verb.ToUpperInvariant() + " " + operation.Path)}</c>.</summary>")
                    .WithBlock($"public sealed record {name}", body =>
                    {
                        var first = true;
                        foreach (var member in Members(operation, name))
                        {
                            if (!first)
                            {
                                body = body.WithLine();
                            }

                            first = false;
                            body = body
                                .WithLine($"/// <summary>{Describe(member.Parameter)}</summary>")
                                .WithLine(member.Required
                                    ? $"public required {member.Type} {member.Property} {{ get; init; }}"
                                    : $"public {member.Type} {member.Property} {{ get; init; }} = {member.Default};");
                        }

                        return body;
                    });

                return (
                    Name: name,
                    Source: GeneratedFile.Render(
                        writer,
                        Path.Combine(directory, ModelDirection.Requests, settings.FileName(name)),
                        settings.ContractsNamespace));
            })
            .ToList();

        return (
            rendered.Select(static item => item.Source).ToList(),
            rendered.Select(static item => item.Name).ToList());
    }

    /// <summary>
    /// The document's description of a parameter and the example it writes, or the tag the member
    /// already spells out.
    /// </summary>
    private static string Describe(ParameterInfo parameter)
    {
        var description = string.IsNullOrWhiteSpace(parameter.Description)
            ? $"The <c>{Naming.Xml(parameter.Name)}</c> parameter."
            : Naming.Summary(parameter.Description);
        return Examples.Sentence(parameter.Example) is { } example
            ? $"{description} {example}"
            : description;
    }

    /// <summary>One property of a parameter record.</summary>
    internal sealed record Member(
        ParameterInfo Parameter,
        string Property,
        string Type,
        bool Required,
        string? Default);
}
