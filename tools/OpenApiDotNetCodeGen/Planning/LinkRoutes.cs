namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits one operation's response links as the follow-up calls a caller can take from the answer. A
/// link is not part of the body, so it is not a member of a model: this class holds a
/// <c>const string</c> per declared link naming the call that follows it — the method the client
/// makes, which <see cref="LinkFollowUps"/> names and the client emits — and documents it with the
/// parameters the follow-up supplies, so a caller that reads the link knows which call to make and
/// what the response hands it.
/// </summary>
internal static class LinkRoutes
{
    /// <summary>The suffix the class takes after the method name whose response declares the links.</summary>
    internal const string Suffix = "Links";

    /// <summary>True when the selected response declares a link that names an operation to follow.</summary>
    internal static bool Applies(OperationInfo operation) => LinkFollowUps.Links(operation).Count > 0;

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
        // The follow-up names are read from the one place that decides them, so the constant and the
        // call the client emits cannot drift apart.
        var followUps = LinkFollowUps.All(request.Source, request.Names);
        var rendered = request.Source.Operations
            .Where(Applies)
            .Select(operation =>
            {
                var name = TypeName(request.Names[operation], request.Source);

                return (
                    Name: name,
                    Source: GeneratedFile.Render(
                        WriteClass(name, operation, followUps),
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
    private static CodeWriter WriteClass(
        string name,
        OperationInfo operation,
        IReadOnlyDictionary<OperationInfo, IReadOnlyList<LinkFollowUp?>> followUps)
    {
        var call = Naming.Xml(operation.Verb.ToUpperInvariant() + " " + operation.Path);
        var writer = CodeWriter.Empty
            .WithLine($"/// <summary>The links of <c>{call}</c>: the calls that follow this response.</summary>")
            .WithLine($"public static class {name}")
            .WithLine("{")
            .WithIndent();

        var taken = new HashSet<string>(StringComparer.Ordinal) { name };
        var links = LinkFollowUps.Links(operation);
        var calls = followUps[operation];
        for (var index = 0; index < links.Count; index++)
        {
            if (index > 0)
            {
                writer = writer.WithLine();
            }

            var (target, route) = Route(links[index], calls[index]);
            var member = Unique(taken, Naming.Pascal(links[index].Name));
            writer = writer
                .WithLine($"/// <summary>{Describe(links[index], target, route)}</summary>")
                .WithLine($"public const string {member} = \"{Naming.Literal(route)}\";");
        }

        return writer
            .WithOutdent()
            .WithLine("}");
    }

    /// <summary>
    /// What a caller reads for one link: the call the client makes for it when the link points at an
    /// operation this document declares, and otherwise the reference the document writes, which may
    /// point into another document.
    /// </summary>
    private static (OperationInfo? Target, string Route) Route(LinkInfo link, LinkFollowUp? followUp) =>
        followUp is not null
            ? (followUp.Target, followUp.MethodName)
            : (null, link.OperationRef ?? link.OperationId ?? string.Empty);

    /// <summary>
    /// What one route is: the call the document points at, and what the follow-up supplies it. A link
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