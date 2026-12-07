namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// Turns one document into the sources a build adds: the core's five stages run in emit-only mode,
/// so the run answers every file as text and never opens one, and each file becomes a hint below the
/// folder the document's name gives it.
/// </summary>
internal static class Generation
{
    /// <summary>The sources <paramref name="document"/> generates, or the sentence naming why it generated none.</summary>
    public static GenerationOutput Sources(ApiDocument document)
    {
        // The document's folder is the tree every hint is relative to, and the core keeps a
        // non-split emit-only run's folders under it, so one root holds the answers.
        var directory = System.IO.Path.GetDirectoryName(document.Path);
        var root = System.IO.Path.GetFullPath(string.IsNullOrEmpty(directory) ? "." : directory);

        GenerationResult result;
        try
        {
            result = CodeGenerator.GenerateText(document.Path, document.Text, root);
        }
        catch (Exception exception)
        {
            return GenerationOutput.Failed(
                $"the OpenAPI document '{document.Path}' could not be generated: {exception.Message}");
        }

        if (!result.Succeeded)
        {
            return GenerationOutput.Failed(Describe(document, result));
        }

        var folder = document.Folder();
        var sources = result.Files
            .Select(file => new ApiSource(folder + "/" + Hints.Of(result.SdkDirectory, file.Path), file.Text))
            .OrderBy(static source => source.HintName, StringComparer.Ordinal)
            .ToList();

        return new GenerationOutput(sources, null);
    }

    private static string Describe(ApiDocument document, GenerationResult result) =>
        result.Status switch
        {
            GenerationStatus.LintFailed => $"the OpenAPI document '{document.Path}' has lint errors.",
            _ => $"the OpenAPI document '{document.Path}' could not be generated: " +
                (result.Failure?.Message ?? "no file was emitted."),
        };
}