namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// Turns one document into what a build adds: the core's five stages run in emit-only mode with the
/// settings the build supplied, so the run answers every file as text and never opens one, each file
/// becomes a hint below the folder the document's name gives it, and every lint finding it read
/// becomes a diagnostic at the document.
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
            result = CodeGenerator.GenerateText(
                new TextGenerationRequest(
                    Path: document.Path,
                    Text: document.Text,
                    RootDirectory: root,
                    ClientNamespace: document.Settings.Namespace,
                    ContractsNamespace: document.Settings.ContractsNamespace,
                    ClientName: document.Settings.ClientName,
                    BaseUrl: document.Settings.BaseUrl,
                    ModelDomains: document.Settings.ModelDomains));
        }
        catch (Exception exception)
        {
            return GenerationOutput.Failed(
                $"the OpenAPI document '{document.Path}' could not be generated: {exception.Message}");
        }

        var diagnostics = result.LintFindings
            .Select(finding => LintDiagnostics.At(document.Path, finding))
            .ToList();

        if (!result.Succeeded)
        {
            // Lint errors are the findings themselves, so a build reports each one where it fired
            // instead of one sentence saying the document had some.
            return result.Status == GenerationStatus.LintFailed && diagnostics.Count > 0
                ? GenerationOutput.Of([], diagnostics)
                : GenerationOutput.Failed(Describe(document, result));
        }

        var folder = document.Folder();
        var sources = result.Files
            .Select(file => new ApiSource(folder + "/" + Hints.Of(result.SdkDirectory, file.Path), file.Text))
            .OrderBy(static source => source.HintName, StringComparer.Ordinal)
            .ToList();

        return GenerationOutput.Of(sources, diagnostics);
    }

    /// <summary>The sentence a refused document reports, with the path it was read from.</summary>
    private static string Describe(ApiDocument document, GenerationResult result) =>
        result.Status switch
        {
            GenerationStatus.LintFailed => $"the OpenAPI document '{document.Path}' has lint errors.",
            _ => $"the OpenAPI document '{document.Path}' could not be generated: " +
                (result.Failure?.Message ?? "no file was emitted."),
        };
}