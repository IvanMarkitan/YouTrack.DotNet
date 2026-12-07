using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// One document the compilation names as an <c>AdditionalFile</c>, as the text the compiler read.
/// A document is the pipeline's input, so it holds nothing but two strings: an
/// <see cref="AdditionalText"/> compares by reference and would be rebuilt on every edit, while a
/// value record of the path and the text lets Roslyn reuse the transform when a rebuild finds the
/// same bytes.
/// </summary>
/// <param name="Path">The path the build named, used for the run and its hints.</param>
/// <param name="Text">The document itself, JSON or YAML.</param>
internal sealed record ApiDocument(string Path, string Text)
{
    /// <summary>The JSON extension a document is matched by.</summary>
    public const string JsonExtension = ".openapi.json";

    /// <summary>The YAML extension a document is matched by.</summary>
    public const string YamlExtension = ".openapi.yaml";

    /// <summary>True when the build named a document this generator reads.</summary>
    public static bool IsDocument(string path) =>
        path.EndsWith(JsonExtension, StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(YamlExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the text the build handed over, or answers null when the file has none — a document
    /// that cannot be read is left to the build to report rather than turned into an empty one.
    /// </summary>
    public static ApiDocument? Read(AdditionalText file, CancellationToken cancellationToken) =>
        file.GetText(cancellationToken)?.ToString() is { } text
            ? new ApiDocument(file.Path, text)
            : null;

    /// <summary>
    /// The one folder a document's sources sit under, so two documents in one compilation do not
    /// claim the same hint: <c>petstore.openapi.json</c> writes under <c>petstore</c>.
    /// </summary>
    public string Folder()
    {
        var name = Path.Replace('\\', '/');
        var file = name.Substring(name.LastIndexOf('/') + 1);
        foreach (var extension in new[] { JsonExtension, YamlExtension })
        {
            if (file.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                file = file.Substring(0, file.Length - extension.Length);
                break;
            }
        }

        file = System.IO.Path.GetFileNameWithoutExtension(file);
        return file.Length == 0 ? "document" : Hints.Clean(file);
    }
}