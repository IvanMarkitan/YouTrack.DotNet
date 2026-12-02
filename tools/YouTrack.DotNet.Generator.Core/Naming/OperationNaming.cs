using System.Globalization;

namespace YouTrack.DotNet.Generator;

/// <summary>Assigns the globally unique method name each operation gets on the client.</summary>
internal static class OperationNaming
{
    public static Dictionary<OperationInfo, string> Assign(IEnumerable<OperationInfo> operations)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new Dictionary<OperationInfo, string>();

        foreach (var operation in operations)
        {
            var method = OperationPlan.BuildMethodName(operation);
            if (!counts.TryGetValue(method, out var count))
            {
                counts[method] = 1;
                names[operation] = method;
            }
            else
            {
                counts[method] = ++count;
                names[operation] = method + count.ToString(CultureInfo.InvariantCulture);
            }
        }

        return names;
    }
}