using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the functional shape of the two emitter folders: a collection is built with
/// <c>Select</c>, <c>Aggregate</c> or a collection expression instead of a loop that appends to it,
/// and no member answers <c>void</c>. A builder such as <see cref="CodeWriter"/> still threads its
/// value through a loop, because the loop's answer is the writer rather than a list.
/// </summary>
public sealed partial class StatementStyleTests
{
    private static readonly string[] Folders = ["Emitting", "Planning"];

    [Fact]
    public void EmittingAndPlanning_BuildNoCollectionInALoop()
    {
        var loops = Files()
            .SelectMany(path => AccumulatingLoops(Code(File.ReadAllText(path)))
                .Select(loop => $"{Path.GetFileName(path)}:{loop}"))
            .ToList();

        Assert.Empty(loops);
    }

    [Fact]
    public void EmittingAndPlanning_HaveNoVoidMember()
    {
        var members = Files()
            .SelectMany(path => VoidMember()
                .Matches(Code(File.ReadAllText(path)))
                .Select(match => $"{Path.GetFileName(path)}:{match.Value}"))
            .ToList();

        Assert.Empty(members);
    }

    private static IEnumerable<string> Files() =>
        Folders
            .SelectMany(folder => Directory.EnumerateFiles(
                Path.Combine(Root(), "tools", "OpenApiDotNetCodeGen", folder),
                "*.cs"))
            .OrderBy(static path => path, StringComparer.Ordinal);

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    /// <summary>
    /// The loop statements whose body appends to a collection. A loop's own header may call
    /// <c>Add</c> — the <c>while (!used.Add(name))</c> a unique name is taken by does — so only the
    /// body after the header's closing parenthesis is read.
    /// </summary>
    private static IEnumerable<string> AccumulatingLoops(string code)
    {
        var lines = code.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            var header = lines[index].TrimStart();
            if (!header.StartsWith("foreach (", StringComparison.Ordinal) &&
                !header.StartsWith("for (", StringComparison.Ordinal) &&
                !header.StartsWith("while (", StringComparison.Ordinal))
            {
                continue;
            }

            var body = Body(string.Join('\n', lines[index..]));
            if (Appends(body))
            {
                yield return $"{index + 1} {header}";
            }
        }
    }

    /// <summary>
    /// True when a statement in <paramref name="body"/> appends. A nested loop's header is skipped:
    /// the <c>while (!used.Add(name))</c> a unique name is taken by is not an append, and a nested
    /// loop that does append is read as its own loop.
    /// </summary>
    private static bool Appends(string body) =>
        body
            .Split('\n')
            .Where(line =>
            {
                var trimmed = line.TrimStart();
                return !trimmed.StartsWith("foreach (", StringComparison.Ordinal) &&
                    !trimmed.StartsWith("for (", StringComparison.Ordinal) &&
                    !trimmed.StartsWith("while (", StringComparison.Ordinal);
            })
            .Any(static line =>
                line.Contains(".Add(", StringComparison.Ordinal) ||
                line.Contains(".AddRange(", StringComparison.Ordinal));

    /// <summary>The body a loop header governs: a braced block, or the single statement it prefixes.</summary>
    private static string Body(string text)
    {
        var open = text.IndexOf('(');
        var depth = 0;
        var index = open;
        for (; index < text.Length; index++)
        {
            if (text[index] == '(')
            {
                depth++;
            }
            else if (text[index] == ')' && --depth == 0)
            {
                break;
            }
        }

        var body = text[(index + 1)..].TrimStart();
        if (!body.StartsWith('{'))
        {
            var end = body.IndexOf(';');
            return end < 0 ? body : body[..(end + 1)];
        }

        var level = 0;
        for (var cursor = 0; cursor < body.Length; cursor++)
        {
            if (body[cursor] == '{')
            {
                level++;
            }
            else if (body[cursor] == '}' && --level == 0)
            {
                return body[..(cursor + 1)];
            }
        }

        return body;
    }

    /// <summary>
    /// The source with comments and string literals blanked, so a loop or a <c>void</c> spelled
    /// inside a string — the emitted text of a generated file — is not read as code here.
    /// </summary>
    private static string Code(string source)
    {
        var code = new StringBuilder(source.Length);
        for (var index = 0; index < source.Length; index++)
        {
            var current = source[index];
            if (current == '/' && index + 1 < source.Length && source[index + 1] == '/')
            {
                while (index < source.Length && source[index] != '\n')
                {
                    index++;
                }

                code.Append('\n');
                continue;
            }

            if (current != '"')
            {
                code.Append(current);
                continue;
            }

            index++;
            while (index < source.Length && source[index] != '"' && source[index] != '\n')
            {
                index += source[index] == '\\' ? 2 : 1;
            }

            code.Append("\"\"");
        }

        return code.ToString();
    }

    [GeneratedRegex(@"\bvoid\s+[A-Za-z_]\w*\s*\(")]
    private static partial Regex VoidMember();
}