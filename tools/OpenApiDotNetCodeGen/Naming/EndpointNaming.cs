using System.Globalization;
using System.Text;

namespace OpenApiDotNetCodeGen;

/// <summary>Maps an operation to the <c>ApiEndpoints</c> group and constant that carries its route.</summary>
internal static class EndpointNaming
{
    public const string RootGroup = "Root";

    public static string Group(OperationInfo operation)
    {
        var first = Route(operation.Path).Split('/').FirstOrDefault();
        return first is null || first.StartsWith('{') ? RootGroup : Naming.Pascal(first);
    }

    public static string BaseSegment(OperationInfo operation)
    {
        var first = Route(operation.Path).Split('/').FirstOrDefault();
        return first is null || first.StartsWith('{') ? string.Empty : first;
    }

    /// <summary>
    /// The part of <paramref name="template"/> that follows <paramref name="baseSegment"/>, or
    /// <see langword="null"/> when the route spells that first segment differently and has to
    /// stand alone.
    /// </summary>
    public static string? Remainder(string template, string baseSegment)
    {
        if (baseSegment.Length == 0 || template.Length <= baseSegment.Length)
        {
            return null;
        }

        return template.StartsWith(baseSegment, StringComparison.Ordinal) && template[baseSegment.Length] == '/'
            ? template[baseSegment.Length..]
            : null;
    }

    /// <summary>Turns a path into a constant name such as <c>ByIdAttachments</c>.</summary>
    public static string Constant(OperationInfo operation, string group, string baseSegment)
    {
        var segments = Route(operation.Path).Split('/');
        var start = group == RootGroup || segments[0] != baseSegment ? 0 : 1;
        if (segments.Length <= start)
        {
            return "Base";
        }

        var builder = new StringBuilder();
        foreach (var segment in segments.Skip(start))
        {
            if (segment.Length > 2 && segment[0] == '{' && segment[^1] == '}')
            {
                builder.Append("By").Append(Naming.Pascal(segment[1..^1]));
            }
            else
            {
                builder.Append(Naming.Pascal(segment));
            }
        }

        return builder.ToString();
    }

    /// <summary>One constant per distinct path in a group, in spec order.</summary>
    public static IReadOnlyList<(string Path, string Name)> ForGroup(
        IEnumerable<OperationInfo> operations,
        string group)
    {
        var list = operations as IList<OperationInfo> ?? operations.ToList();
        var baseSegment = list.Count == 0 ? string.Empty : BaseSegment(list[0]);
        var result = new List<(string Path, string Name)>();
        var used = new HashSet<string>(StringComparer.Ordinal) { "Base" };

        foreach (var operation in list)
        {
            var path = Route(operation.Path);
            if (result.Any(item => item.Path == path))
            {
                continue;
            }

            var name = Constant(operation, group, baseSegment);
            if (name == "Base" && path == baseSegment)
            {
                result.Add((path, "Base"));
                continue;
            }

            if (name == group)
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
        string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries));
}