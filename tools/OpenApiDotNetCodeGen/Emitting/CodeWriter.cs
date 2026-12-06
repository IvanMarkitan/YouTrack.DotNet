namespace OpenApiDotNetCodeGen;

/// <summary>
/// An immutable line list for one generated C# file. Every operation answers a new writer, so a
/// file grows by threading the value through a fold and no two callers can share mutable state.
/// </summary>
internal sealed record CodeWriter(IReadOnlyList<string> Lines, int Indent)
{
    /// <summary>The empty file: no line yet, at no indentation.</summary>
    public static CodeWriter Empty { get; } = new([], 0);

    /// <summary>
    /// Adds one line, indented four spaces per level. An empty line carries no spaces, because the
    /// repository's editorconfig strips trailing whitespace.
    /// </summary>
    public CodeWriter WithLine(string text = "") =>
        this with
        {
            Lines = [.. Lines, text.Length == 0 ? "\n" : new string(' ', Indent * 4) + text + "\n"],
        };

    /// <summary>
    /// Adds a braced block: the header line, an opening brace, the body at one level deeper and a
    /// closing brace.
    /// </summary>
    public CodeWriter WithBlock(string header, Func<CodeWriter, CodeWriter> body) =>
        body(WithLine(header).WithLine("{").WithIndent()).WithOutdent().WithLine("}");

    /// <summary>Answers a writer whose next line sits one level deeper.</summary>
    public CodeWriter WithIndent() => this with { Indent = Indent + 1 };

    /// <summary>Answers a writer whose next line sits one level shallower.</summary>
    public CodeWriter WithOutdent() => this with { Indent = Indent - 1 };

    /// <summary>Adds already-formatted text, such as one writer's completed body.</summary>
    public CodeWriter WithRaw(string text) => this with { Lines = [.. Lines, text] };

    /// <summary>The file's text.</summary>
    public string Text => string.Concat(Lines);
}