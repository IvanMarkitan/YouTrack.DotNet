using System.Globalization;
using System.Text;

namespace OpenApiDotNetCodeGen;

/// <summary>Maps an operation to the <c>ApiEndpoints</c> group and constant that carries its route.</summary>
internal static class EndpointNaming
{
    public const string RootGroup = "Root";

    /// <summary>
    /// Segments that say where the API lives rather than what it serves: <c>/api/v1/pets</c> and
    /// <c>/v2/pets</c> both serve pets, so the group is <c>Pets</c>, not <c>V1</c> or <c>Api</c>.
    /// </summary>
    private static readonly HashSet<string> ContainerSegments =
        new(StringComparer.OrdinalIgnoreCase) { "api", "rest" };

    public static string Group(OperationInfo operation, IEnumerable<TagInfo>? tags = null)
    {
        // A declared tag says what the operation serves, whatever its path spells. A tag the
        // document nests under a parent is grouped beneath it.
        var tag = operation.Tags.FirstOrDefault(static tag => !string.IsNullOrWhiteSpace(tag));
        if (tag is not null)
        {
            return Chain(tag, tags ?? []);
        }

        var segments = Segments(operation);
        if (segments.Length == 0)
        {
            // A bare "/" names no segment, and the empty name has always become Value.
            return Naming.Pascal(string.Empty);
        }

        var index = FirstResourceIndex(segments);
        return index < segments.Length && !segments[index].StartsWith('{')
            ? Naming.Pascal(segments[index])
            : RootGroup;
    }

    /// <summary>
    /// The group a tag names through the hierarchy the root <c>tags</c> array declares: the tag and
    /// each parent above it, from the root down, joined by a dot. A tag nested under <c>Issues</c>
    /// therefore reads <c>Issues.IssueAttachments</c> rather than standing alone. A parent the
    /// document writes but does not declare still names a level, and a chain that repeats a name —
    /// a document that makes a tag its own ancestor — stops at the repeat rather than looping.
    /// </summary>
    private static string Chain(string tag, IEnumerable<TagInfo> tags)
    {
        var parents = tags
            .GroupBy(static value => value.Name, StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => group.First().Parent,
                StringComparer.Ordinal);

        var chain = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? current = tag;
        while (!string.IsNullOrWhiteSpace(current) && seen.Add(current))
        {
            chain.Add(current);
            current = parents.GetValueOrDefault(current);
        }

        chain.Reverse();
        return string.Join(".", chain.Select(Naming.Pascal));
    }

    /// <summary>
    /// The identifier a group's types are named by: its segments run together, so
    /// <c>Issues.IssueAttachments</c> reads <c>IssuesIssueAttachments</c>. A group with no parent
    /// keeps the name it had.
    /// </summary>
    public static string TypeName(string group) => string.Concat(group.Split('.'));

    /// <summary>The last segment of a group's chain, which names its files.</summary>
    public static string Leaf(string group) => group[(group.LastIndexOf('.') + 1)..];

    /// <summary>The folder a group's files are written to, one level per segment of its chain.</summary>
    public static string Folder(string directory, string group) =>
        Path.Combine([directory, .. group.Split('.')]);

    /// <summary><c>v1</c>, <c>V2</c> and <c>v1.0</c> number the API, not a resource.</summary>
    internal static bool IsVersionSegment(string segment)
    {
        if (segment.Length < 2 || (segment[0] != 'v' && segment[0] != 'V') ||
            !char.IsDigit(segment[1]))
        {
            return false;
        }

        var digits = 1;
        for (var index = 2; index < segment.Length; index++)
        {
            if (char.IsDigit(segment[index]))
            {
                digits++;
                continue;
            }

            if (segment[index] == '.' && digits > 0)
            {
                digits = 0;
                continue;
            }

            return false;
        }

        return digits > 0;
    }

    /// <summary>
    /// The literal prefix a slice's routes share: the version and container segments that only
    /// locate the API, plus the resource segment that names the group. A route under
    /// <c>/v1/customers</c> therefore reads <c>Base = "v1/customers"</c> rather than an
    /// <c>Base</c> of <c>"v1"</c> and a constant repeating the resource segment.
    /// </summary>
    public static string Prefix(OperationInfo operation)
    {
        var segments = Segments(operation);
        var index = FirstResourceIndex(segments);
        var end = index < segments.Length && !segments[index].StartsWith('{') ? index + 1 : index;
        return string.Join("/", segments.Take(end));
    }

    /// <summary>The path's segments, without the empty ones a leading or trailing slash leaves.</summary>
    private static string[] Segments(OperationInfo operation) =>
        Route(operation.Path).Split('/', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// The index of the first segment that can name a resource, past the version and container
    /// segments; it is the path's length when the path holds nothing else.
    /// </summary>
    private static int FirstResourceIndex(string[] segments)
    {
        var index = 0;
        while (index < segments.Length &&
               (IsVersionSegment(segments[index]) || ContainerSegments.Contains(segments[index])))
        {
            index++;
        }

        return index;
    }

    /// <summary>
    /// The part of <paramref name="template"/> that follows <paramref name="prefix"/>, or
    /// <see langword="null"/> when the route spells that prefix differently and has to
    /// stand alone.
    /// </summary>
    public static string? Remainder(string template, string prefix)
    {
        if (prefix.Length == 0 || template.Length <= prefix.Length)
        {
            return null;
        }

        return template.StartsWith(prefix, StringComparison.Ordinal) && template[prefix.Length] == '/'
            ? template[prefix.Length..]
            : null;
    }

    /// <summary>Turns a path into a constant name such as <c>ByIdAttachments</c>.</summary>
    public static string Constant(OperationInfo operation, string prefix)
    {
        var path = Route(operation.Path);
        if (path == prefix)
        {
            return "Base";
        }

        // A route that spells its prefix differently stands alone, so its whole path is named.
        var remainder = Remainder(path, prefix) ?? path;
        var segments = remainder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return "Base";
        }

        var builder = new StringBuilder();
        foreach (var segment in segments)
        {
            builder.Append(RouteTemplate.Name(segment));
        }

        return builder.ToString();
    }

    /// <summary>One constant per distinct path in a group, in spec order.</summary>
    public static IReadOnlyList<(string Path, string Name)> ForGroup(
        IEnumerable<OperationInfo> operations,
        string group)
    {
        var list = operations as IList<OperationInfo> ?? operations.ToList();
        var prefix = list.Count == 0 ? string.Empty : Prefix(list[0]);
        var result = new List<(string Path, string Name)>();
        var used = new HashSet<string>(StringComparer.Ordinal) { "Base" };

        foreach (var operation in list)
        {
            var path = Route(operation.Path);
            if (result.Any(item => item.Path == path))
            {
                continue;
            }

            var name = Constant(operation, prefix);
            if (name == "Base" && path == prefix)
            {
                result.Add((path, "Base"));
                continue;
            }

            if (name == TypeName(group))
            {
                // A member may not be named like its enclosing type, so the group's own name falls
                // back to the numbered Base scheme.
                name = "Base";
            }

            var unique = name;
            var suffix = 2;
            while (!used.Add(unique))
            {
                unique = name + suffix++.ToString(CultureInfo.InvariantCulture);
            }

            result.Add((path, unique));
        }

        return result;
    }

    public static string Route(string path) =>
        string.Join("/", path.Split('/', StringSplitOptions.RemoveEmptyEntries));
}