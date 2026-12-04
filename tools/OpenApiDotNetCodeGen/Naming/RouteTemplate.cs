using System.Text;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Reads the <c>{name}</c> placeholders of a route template. A placeholder need not fill the whole
/// of its segment — <c>{Sid}.json</c> is one segment holding a value and a literal suffix — so the
/// scan looks inside a segment rather than at the segment as a whole.
/// </summary>
internal static class RouteTemplate
{
    /// <summary>Every placeholder name the template declares, in the order it appears.</summary>
    public static IEnumerable<string> Names(string template)
    {
        var index = 0;
        while (index < template.Length)
        {
            var open = template.IndexOf('{', index);
            if (open < 0)
            {
                yield break;
            }

            var close = template.IndexOf('}', open + 1);
            if (close < 0)
            {
                yield break;
            }

            var name = template[(open + 1)..close];
            if (name.Length > 0)
            {
                yield return name;
            }

            index = close + 1;
        }
    }

    /// <summary>
    /// The C# name a segment contributes to a method or an endpoint constant: a placeholder reads
    /// <c>By&lt;Name&gt;</c> wherever it sits, so <c>{Sid}.json</c> gives <c>BySidJson</c> and a
    /// literal <c>pets</c> gives <c>Pets</c>.
    /// </summary>
    public static string Name(string segment)
    {
        var builder = new StringBuilder(segment.Length);
        var index = 0;
        while (index < segment.Length)
        {
            var open = segment.IndexOf('{', index);
            var close = open < 0 ? -1 : segment.IndexOf('}', open + 1);
            if (open < 0 || close < 0)
            {
                builder.Append(Naming.Pascal(segment[index..]));
                break;
            }

            // The text before the placeholder belongs to the segment, so petals.json and
            // petals/{id}.json must not name the same member.
            var literal = segment[index..open];
            if (literal.Length > 0)
            {
                builder.Append(Naming.Pascal(literal));
            }

            builder.Append("By").Append(Naming.Pascal(segment[(open + 1)..close]));
            index = close + 1;
        }

        return builder.ToString();
    }
}