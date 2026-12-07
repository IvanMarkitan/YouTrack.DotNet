using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// One document the compilation names as an <c>AdditionalFile</c>, as the text the compiler read and
/// the settings the build gave it. A document is the pipeline's input, so it holds nothing but
/// values: an <see cref="AdditionalText"/> compares by reference and would be rebuilt on every edit,
/// while a record of the path, the text and the settings lets Roslyn reuse the transform when a
/// rebuild finds the same bytes.
/// </summary>
/// <param name="Path">The path the build named, used for the run and its hints.</param>
/// <param name="Text">The document itself, JSON or YAML.</param>
/// <param name="Settings">The names and policy the build or the document's metadata supplied.</param>
internal sealed record ApiDocument(string Path, string Text, GeneratorSettings Settings)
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
    /// Reads the text the build handed over and the settings beside it, or answers null when the
    /// file has no text — a document that cannot be read is left to the build to report rather than
    /// turned into an empty one.
    /// </summary>
    public static ApiDocument? Read(
        AdditionalText file,
        AnalyzerConfigOptionsProvider provider,
        CancellationToken cancellationToken) =>
        file.GetText(cancellationToken)?.ToString() is { } text
            ? new ApiDocument(file.Path, text, GeneratorSettings.Read(provider, file))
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