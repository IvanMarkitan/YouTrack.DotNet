namespace OpenApiDotNetCodeGen;

/// <summary>
/// Names the call a response link makes when the operation it points at lives in the same document.
/// The link class writes that name beside its constant and the client emits the call under it, so a
/// caller reads one name for the follow-up and one for the operation it stands for instead of wiring
/// the request itself.
/// </summary>
internal static class LinkFollowUps
{
    /// <summary>
    /// The links of one operation that name where they point: by <c>operationId</c> or by
    /// <c>operationRef</c>. A link that names neither points nowhere, so the lint reports it and no
    /// constant and no call are written for it.
    /// </summary>
    internal static IReadOnlyList<LinkInfo> Links(OperationInfo operation) =>
        operation.Response.Links
            .Where(static link =>
                !string.IsNullOrEmpty(link.OperationId) || !string.IsNullOrEmpty(link.OperationRef))
            .ToList();

    /// <summary>
    /// The operation ids the document declares, each with the operation it names. A document that
    /// repeats an id keeps the first: the loader names the method from the same order.
    /// </summary>
    internal static Dictionary<string, OperationInfo> Targets(DocumentPlan source)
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
    /// The call each link makes, one entry per operation in document order and each list parallel to
    /// <see cref="Links"/>: the entry is null where the link names a document the run cannot see, so a
    /// caller can read the two lists side by side.
    /// </summary>
    internal static IReadOnlyDictionary<OperationInfo, IReadOnlyList<LinkFollowUp?>> All(
        DocumentPlan source,
        IReadOnlyDictionary<OperationInfo, string> names)
    {
        var namer = new Namer(source, names);
        return source.Operations.ToDictionary(
            static operation => operation,
            operation => (IReadOnlyList<LinkFollowUp?>)Links(operation)
                .Select(link => namer.Of(operation, link))
                .ToList());
    }

    /// <summary>
    /// The one place a follow-up is named, so the link class and the client cannot disagree: the link
    /// key read as an identifier, the operation whose response carries it, and <c>Async</c>. A name an
    /// operation already takes keeps a <c>_</c> instead, the way a repeated link constant does.
    /// </summary>
    private sealed class Namer
    {
        private readonly DocumentPlan _document;
        private readonly IReadOnlyDictionary<string, OperationInfo> _targets;
        private readonly IReadOnlyDictionary<OperationInfo, string> _names;
        private readonly HashSet<string> _taken;

        internal Namer(DocumentPlan document, IReadOnlyDictionary<OperationInfo, string> names)
        {
            _document = document;
            _targets = Targets(document);
            _names = names;
            _taken = new HashSet<string>(names.Values, StringComparer.Ordinal);
        }

        internal LinkFollowUp? Of(OperationInfo source, LinkInfo link)
        {
            if (link.OperationId is not { Length: > 0 } id || !_targets.TryGetValue(id, out var target))
            {
                return null;
            }

            // The arguments are settled here, beside the name, because both are read from the same
            // document and the emitted call and its remark must agree on what the link supplies.
            var (arguments, unread) = new LinkArguments(_document, source).Read(link, target);

            return new LinkFollowUp(
                source,
                link,
                target,
                Unique(Naming.Pascal(link.Name) + "From" + GeneratedTypeName.Stem(_names[source]) + "Async"),
                arguments,
                unread);
        }

        private string Unique(string candidate)
        {
            while (!_taken.Add(candidate))
            {
                candidate += "_";
            }

            return candidate;
        }
    }
}