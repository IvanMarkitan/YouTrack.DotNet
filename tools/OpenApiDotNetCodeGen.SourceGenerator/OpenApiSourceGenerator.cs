using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// The incremental generator a consumer's compilation loads. Every <c>*.openapi.json</c> or
/// <c>*.openapi.yaml</c> the build declares as an <c>AdditionalFile</c> becomes one client: the
/// document is read as text with the settings the build gave it, the core parses and emits it
/// without touching the disk, each file it answers is added to the compilation under a hint the
/// document's name prefixes, and each lint finding it reports becomes a diagnostic at the document.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class OpenApiSourceGenerator : IIncrementalGenerator
{
    /// <summary>The one refusal diagnostic: a document the core could not generate at all.</summary>
    public static readonly DiagnosticDescriptor NotGenerated = new(
        id: "OPENAPI001",
        title: "The OpenAPI document could not be generated",
        messageFormat: "{0}",
        category: LintDiagnostics.Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The document was matched as an OpenAPI document but the generator could not emit a client for it.");

    /// <summary>Registers the incremental pipeline.</summary>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // The input is the document's text and settings rather than the AdditionalText itself: an
        // additional file compares by reference, so a value record is what lets a rebuild reuse the
        // step when neither the bytes nor the settings changed. Reading the per-file metadata needs
        // the AdditionalText, so the options provider is combined in before the transform.
        var documents = context.AdditionalTextsProvider
            .Where(static file => ApiDocument.IsDocument(file.Path))
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (pair, cancellationToken) => ApiDocument.Read(pair.Left, pair.Right, cancellationToken))
            .Where(static document => document is not null)
            .Select(static (document, _) => document!);

        // A document's answer is flattened into one item per file and per finding, so each emitted
        // file is its own source-output step: an edit that changes one model's text re-adds that file
        // and leaves the document's other nine cached, and a lint warning costs nothing in the file
        // that did not change.
        var entries = documents
            .Select(static (document, _) => Generation.Sources(document))
            .SelectMany(static (output, _) => output.Entries());

        context.RegisterSourceOutput(
            entries,
            static (production, entry) => Produce(production, entry));
    }

    private static void Produce(SourceProductionContext context, GenerationEntry entry)
    {
        switch (entry)
        {
            case GenerationEntry.Source source:
                context.AddSource(source.File.HintName, source.File.Text);
                break;
            case GenerationEntry.Note note:
                context.ReportDiagnostic(At(note.Finding));
                break;
            case GenerationEntry.Refused refused:
                context.ReportDiagnostic(Diagnostic.Create(NotGenerated, Location.None, refused.Failure));
                break;
        }
    }

    /// <summary>One lint finding as a diagnostic placed at the document it was read from.</summary>
    private static Diagnostic At(ApiDiagnostic finding) =>
        Diagnostic.Create(
            LintDiagnostics.Descriptor(finding),
            Location.Create(
                finding.Path,
                default,
                new LinePositionSpan(new LinePosition(0, 0), new LinePosition(0, 0))),
            finding.Message);
}