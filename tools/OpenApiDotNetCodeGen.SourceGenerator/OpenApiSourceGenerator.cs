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

        context.RegisterSourceOutput(
            documents.Select(static (document, _) => Generation.Sources(document)),
            static (production, output) => Produce(production, output));
    }

    private static void Produce(SourceProductionContext context, GenerationOutput output)
    {
        if (output.Failure is { } failure)
        {
            context.ReportDiagnostic(Diagnostic.Create(NotGenerated, Location.None, failure));
            return;
        }

        foreach (var source in output.Sources)
        {
            context.AddSource(source.HintName, source.Text);
        }
    }
}