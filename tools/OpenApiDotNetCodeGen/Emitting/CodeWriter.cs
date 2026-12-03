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

    public void Write(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, _builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public override string ToString() => _builder.ToString();
}