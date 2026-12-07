namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits one operation's response links as the follow-up routes a caller can take from the answer. A
/// link is not part of the body, so it is not a member of a model: this class holds a
/// <c>const string</c> per declared link — the operation it points at, named the way the client
/// names it — and documents it with the parameters the follow-up call supplies, so a caller that
/// reads the link knows both which call to make and what the response hands it.
/// </summary>
internal static class LinkRoutes
{
    /// <summary>The suffix the class takes after the method name whose response declares the links.</summary>
    internal const string Suffix = "Links";

    /// <summary>True when the selected response declares a link that names an operation to follow.</summary>
    internal static bool Applies(OperationInfo operation) => Links(operation).Count > 0;

    /// <summary>
    /// The name the class takes: the method name without its <c>Async</c> ending, then
    /// <see cref="Suffix"/>. A component schema already named that keeps its name, so the class takes
    /// a numbered suffix instead.
    /// </summary>
    internal static string TypeName(string methodName, DocumentPlan source) =>
        GeneratedTypeName.Take(GeneratedTypeName.Stem(methodName), Suffix, source);

    /// <summary>
    /// Renders one class per operation whose selected response declares a link, and answers the files
    /// beside the names of the classes they declare. A link is read from a response, so the class
    /// lands beside the response models whatever the model-domain policy chose for the schemas.
    /// </summary>
    internal static (IReadOnlyList<GeneratedSource> Sources, IReadOnlyList<string> Names) Emit(
        LinkRoutesRequest request)
    {
        var routes = new Routes(Targets(request.Source), request.Names);
        var rendered = request.Source.Operations
            .Where(Applies)
            .Select(operation =>
            {
                var name = TypeName(request.Names[operation], request.Source);

                return (
                    Name: name,
                    Source: GeneratedFile.Render(
                        WriteClass(name, operation, routes),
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

    /// <summary>The class and one route constant per link, in document order.</summary>
    private static CodeWriter WriteClass(string name, OperationInfo operation, Routes routes)
    {
        var call = Naming.Xml(operation.Verb.ToUpperInvariant() + " " + operation.Path);
        var writer = CodeWriter.Empty
            .WithLine($"/// <summary>The links of <c>{call}</c>: the calls that follow this response.</summary>")
            .WithLine($"public static class {name}")
            .WithLine("{")
            .WithIndent();

        var taken = new HashSet<string>(StringComparer.Ordinal) { name };
        var first = true;
        foreach (var link in Links(operation))
        {
            if (!first)
            {
                writer = writer.WithLine();
            }

            first = false;
            var (target, route) = Route(link, routes);
            var member = Unique(taken, Naming.Pascal(link.Name));
            writer = writer
                .WithLine($"/// <summary>{Describe(link, target, route)}</summary>")
                .WithLine($"public const string {member} = \"{Naming.Literal(route)}\";");
        }

        return writer
            .WithOutdent()
            .WithLine("}");
    }

    /// <summary>The operation each declared id names, and the method name each operation takes.</summary>
    private sealed record Routes(
        IReadOnlyDictionary<string, OperationInfo> Targets,
        IReadOnlyDictionary<OperationInfo, string> Names);

    /// <summary>
    /// The links this class can name: the ones that point at an operation, whether by
    /// <c>operationId</c> or by <c>operationRef</c>. A link that names neither points nowhere, so the
    /// lint reports it and no constant is written for it.
    /// </summary>
    private static IReadOnlyList<LinkInfo> Links(OperationInfo operation) =>
        operation.Response.Links
            .Where(static link =>
                !string.IsNullOrEmpty(link.OperationId) || !string.IsNullOrEmpty(link.OperationRef))
            .ToList();

    /// <summary>
    /// The operation a link points at and the name a caller reads: the method the client makes when
    /// the link's <c>operationId</c> names an operation this document declares, and otherwise the
    /// reference the document writes, which may point into another document.
    /// </summary>
    private static (OperationInfo? Target, string Route) Route(LinkInfo link, Routes routes) =>
        link.OperationId is { Length: > 0 } id && routes.Targets.TryGetValue(id, out var target)
            ? (target, routes.Names[target])
            : (null, link.OperationRef ?? link.OperationId ?? string.Empty);

    /// <summary>
    /// The operation ids the document declares, each with the operation it names. A document that
    /// repeats an id keeps the first: the loader names the method from the same order.
    /// </summary>
    private static Dictionary<string, OperationInfo> Targets(DocumentPlan source)
    {
        var targets = new Dictionary<string, OperationInfo>(StringComparer.Ordinal);
        foreach (var operation in source.Operations)
        {
            if (operation.OperationId is { Length: > 0 } id && !targets.ContainsKey(id))
            {
                targets[id] = operation;
            }
        }

        return targets;
    }

    /// <summary>
    /// What one route is: the call the document points at, and what the follow-up sends it. A link
    /// whose operation lies outside this document says what it names without pretending to know the
    /// method it would become.
    /// </summary>
    private static string Describe(LinkInfo link, OperationInfo? target, string route)
    {
        var text = target is null
            ? $"The <c>{Naming.Xml(route)}</c> operation this response links to, as the document writes it."
            : $"The <c>{Naming.Xml(target.Verb.ToUpperInvariant() + " " + target.Path)}</c> call this " +
                $"response links to, which the client makes as <c>{Naming.Xml(route)}</c>.";

        if (link.Parameters.Count > 0)
        {
            text += " It supplies " + Supplies(link.Parameters) + ".";
        }

        if (link.RequestBody is { Length: > 0 } body)
        {
            text += $" It supplies <c>{Naming.Xml(body)}</c> as the request body.";
        }

        return string.IsNullOrWhiteSpace(link.Description)
            ? text
            : text + " " + Naming.Summary(link.Description);
    }

    /// <summary>The parameters a link hands the follow-up call, each with the value it writes.</summary>
    private static string Supplies(IReadOnlyList<LinkParameterInfo> parameters) =>
        string.Join(
            ", ",
            parameters.Select(static parameter =>
                $"<c>{Naming.Xml(parameter.Name)}</c> as <c>{Naming.Xml(parameter.Value)}</c>"));

    /// <summary>
    /// The constant a link takes: its name read as an identifier, kept unique against the class name
    /// and the names already taken, so two links whose keys read the same keep a member each.
    /// </summary>
    private static string Unique(HashSet<string> taken, string candidate)
    {
        while (!taken.Add(candidate))
        {
            candidate += "_";
        }

        return candidate;
    }
}