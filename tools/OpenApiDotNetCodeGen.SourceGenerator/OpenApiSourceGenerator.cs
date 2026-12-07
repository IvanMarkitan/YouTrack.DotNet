using Microsoft.CodeAnalysis;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// The incremental generator a consumer's compilation loads. Every <c>*.openapi.json</c> or
/// <c>*.openapi.yaml</c> the build declares as an <c>AdditionalFile</c> becomes one client: the
/// document is read as text, the core parses and emits it without touching the disk, and each file it
/// answers is added to the compilation under a hint the document's name prefixes.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class OpenApiSourceGenerator : IIncrementalGenerator
{
    /// <summary>The one diagnostic: a document the core refused to generate.</summary>
    public static readonly DiagnosticDescriptor NotGenerated = new(
        id: "OPENAPI001",
        title: "The OpenAPI document could not be generated",
        messageFormat: "{0}",
        category: "OpenApiDotNetCodeGen",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The document was matched as an OpenAPI document but the generator could not emit a client for it.");

    /// <summary>Registers the incremental pipeline.</summary>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // The input is the document's text rather than the AdditionalText itself: an additional file
        // compares by reference, so a value record of two strings is what lets a rebuild reuse the
        // step when the bytes did not change.
        var documents = context.AdditionalTextsProvider
            .Where(static file => ApiDocument.IsDocument(file.Path))
            .Select(static (file, cancellationToken) => ApiDocument.Read(file, cancellationToken))
            .Where(static document => document is not null)
            .Select(static (document, _) => document!);

        // A document's answer is flattened into one item per file, so each emitted file is its own
        // source-output step: an edit that changes one model's text re-adds that file and leaves the
        // document's other nine cached. A refusal is the one item that carries the diagnostic.
        var entries = documents
            .Select(static (document, _) => Generation.Sources(document))
            .SelectMany(static (output, _) => output.Entries());

        context.RegisterSourceOutput(
            entries,
            static (production, entry) => Produce(production, entry));
    }

    private static void Produce(SourceProductionContext context, GenerationEntry entry)
    {
        if (entry.Failure is { } failure)
        {
            context.ReportDiagnostic(Diagnostic.Create(NotGenerated, Location.None, failure));
            return;
        }

        context.AddSource(entry.Source!.HintName, entry.Source.Text);
    }
}