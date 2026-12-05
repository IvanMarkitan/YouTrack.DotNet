using System.Text;

namespace OpenApiDotNetCodeGen;

/// <summary>Indentation-aware builder for generated C# files.</summary>
internal sealed class CodeWriter
{
    private readonly StringBuilder _builder = new();
    private int _indent;

    public void Line(string text = "")
    {
        if (text.Length > 0)
        {
            _builder.Append(' ', _indent * 4);
        }

        _builder.Append(text).Append('\n');
    }

    public void Open(string text)
    {
        Line(text);
        Line("{");
        _indent++;
    }

    public void Close(string suffix = "")
    {
        _indent--;
        Line("}" + suffix);
    }

    public void Indent() => _indent++;

    public void Outdent() => _indent--;

    /// <summary>Appends already-formatted text, such as one writer's completed body.</summary>
    public void Append(string text) => _builder.Append(text);

    /// <summary>
    /// Writes the file. <see cref="Line"/> ends every line with a bare newline so the text the tests
    /// read back is one convention, and the file gets CRLF, the line ending .editorconfig sets for
    /// C# and the one the scaffold writes.
    /// </summary>
    public void Write(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var content = _builder
            .ToString()
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\n", "\r\n", StringComparison.Ordinal);

        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public override string ToString() => _builder.ToString();
}