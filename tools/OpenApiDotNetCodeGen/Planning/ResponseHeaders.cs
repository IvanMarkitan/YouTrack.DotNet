using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Renders the type one response's declared headers are read as. The envelope every method answers
/// carries the wire strings the server sent; this record reads them as the types the document's
/// schemas declare, so a caller reads <c>X-Total-Count</c> as an <c>int</c> rather than splitting the
/// text at the call site.
/// </summary>
internal static class ResponseHeaders
{
    /// <summary>The suffix the type takes after the method name whose response declares the headers.</summary>
    internal const string Suffix = "ResponseHeaders";

    /// <summary>True when the selected response declares a header, so the operation has one to type.</summary>
    internal static bool Applies(OperationInfo operation) => operation.Response.Headers.Count > 0;

    /// <summary>
    /// The name the record takes: the method name without its <c>Async</c> ending, then
    /// <see cref="Suffix"/>. A component schema already named that keeps its name, the way an inline
    /// model does, so the record takes a numbered suffix instead.
    /// </summary>
    internal static string TypeName(string methodName, DocumentPlan source)
    {
        const string ending = "Async";
        var stem = methodName.EndsWith(ending, StringComparison.Ordinal)
            ? methodName[..^ending.Length]
            : methodName;
        var used = new HashSet<string>(
            source.Schemas.Select(static schema => Naming.Pascal(schema.Name)),
            StringComparer.Ordinal);
        var candidate = stem + Suffix;
        for (var number = 2; !used.Add(candidate); number++)
        {
            candidate = stem + number.ToString(CultureInfo.InvariantCulture) + Suffix;
        }

        return candidate;
    }

    /// <summary>
    /// Renders one record per operation whose selected response declares headers, and answers the
    /// files beside the names of the types they declare. The record is a response type the caller
    /// reads, so it lands beside the inline response bodies whatever the model-domain policy chose
    /// for the schemas.
    /// </summary>
    internal static (IReadOnlyList<GeneratedSource> Sources, IReadOnlyList<string> Names) Emit(
        ResponseHeadersRequest request)
    {
        var rendered = request.Source.Operations
            .Where(Applies)
            .Select(operation =>
            {
                var name = TypeName(request.Names[operation], request.Source);
                var members = Members(operation.Response.Headers, name);
                var writer = WriteRecord(name, operation, members);

                return (
                    Name: name,
                    Source: GeneratedFile.Render(
                        writer,
                        Path.Combine(
                            request.Directory,
                            ModelDirection.Responses,
                            request.Settings.FileName(name)),
                        request.Settings.ContractsNamespace));
            })
            .ToList();

        return (
            rendered.Select(static item => item.Source).ToList(),
            rendered.Select(static item => item.Name).ToList());
    }

    /// <summary>
    /// The record and the static read that fills it: one typed member per declared header, then the
    /// expression that reads each one off the envelope's map.
    /// </summary>
    private static CodeWriter WriteRecord(string name, OperationInfo operation, IReadOnlyList<Member> members)
    {
        var call = Naming.Xml(operation.Verb.ToUpperInvariant() + " " + operation.Path);
        var writer = CodeWriter.Empty
            .WithLine($"/// <summary>The response headers of <c>{call}</c>.</summary>")
            .WithLine($"public sealed record {name}")
            .WithLine("{")
            .WithIndent();

        var first = true;
        foreach (var member in members)
        {
            if (!first)
            {
                writer = writer.WithLine();
            }

            first = false;
            writer = writer
                .WithLine($"/// <summary>{Describe(member.Header)}</summary>")
                .WithLine(member.Required
                    ? $"public required {member.Type} {member.Property} {{ get; init; }}"
                    : $"public {member.Type} {member.Property} {{ get; init; }}");
        }

        writer = writer
            .WithLine()
            .WithLine("/// <summary>Reads the headers the server sent as the types their schemas declare.</summary>")
            .WithLine("/// <param name=\"headers\">The headers the response envelope carries.</param>")
            .WithLine("/// <returns>The typed headers.</returns>")
            .WithLine($"public static {name} Read(IReadOnlyDictionary<string, string> headers) => new()")
            .WithLine("{")
            .WithIndent();

        for (var index = 0; index < members.Count; index++)
        {
            var member = members[index];
            writer = writer.WithLine(
                $"{member.Property} = {HeaderTyping.Initializer(member.Header, member.Local)}" +
                (index == members.Count - 1 ? string.Empty : ","));
        }

        return writer
            .WithOutdent()
            .WithLine("};")
            .WithOutdent()
            .WithLine("}");
    }

    /// <summary>
    /// The members the record declares, in document order. Two headers whose names give one property
    /// take an underscore, and so does a property named after its own record; the wire text of an
    /// optional header is held in a local that is kept unique the same way.
    /// </summary>
    private static IReadOnlyList<Member> Members(IReadOnlyList<HeaderInfo> headers, string recordName)
    {
        var reserved = new Reserved(recordName);
        return headers
            .Select(header => ToMember(header, reserved))
            .ToList();
    }

    private static Member ToMember(HeaderInfo header, Reserved reserved)
    {
        var kind = HeaderTyping.KindOf(header);
        var required = HeaderTyping.Required(header);
        var type = HeaderTyping.Type(kind);
        return new Member(
            header,
            reserved.Property(header.Name),
            reserved.Local(header.Name),
            required ? type : type + "?",
            required);
    }

    /// <summary>
    /// The names one record cannot take twice: its own, the properties it declares, and the locals
    /// the read holds wire text in. A header that gives a name already taken takes an underscore,
    /// until it gives one that is free.
    /// </summary>
    private sealed class Reserved(string recordName)
    {
        private readonly HashSet<string> _properties = new(StringComparer.Ordinal);
        private readonly HashSet<string> _locals = new(StringComparer.Ordinal) { "headers" };

        public string Property(string headerName)
        {
            var property = Naming.Pascal(headerName);
            if (string.Equals(property, recordName, StringComparison.Ordinal))
            {
                property += "_";
            }

            while (!_properties.Add(property))
            {
                property += "_";
            }

            return property;
        }

        public string Local(string headerName)
        {
            var local = Naming.Camel(headerName);
            while (!_locals.Add(local))
            {
                local += "_";
            }

            return local;
        }
    }

    /// <summary>The document's description of a header, or the sentence its name already spells out.</summary>
    private static string Describe(HeaderInfo header) =>
        string.IsNullOrWhiteSpace(header.Description)
            ? $"The <c>{Naming.Xml(header.Name)}</c> response header."
            : Naming.Summary(header.Description);

    /// <summary>One member of a headers record.</summary>
    internal sealed record Member(
        HeaderInfo Header,
        string Property,
        string Local,
        string Type,
        bool Required);
}