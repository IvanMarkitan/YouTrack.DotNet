using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using OpenApiDotNetCodeGen.SourceGenerator;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives the generator the way a build does and compiles what it answers, so a test asserts the
/// tree, the diagnostics and a cached rebuild through the compiler rather than by reading the
/// generator's own values. A consumer project turns on implicit usings, so the anchor compilation a
/// test adds to holds them: the emitted files import only the namespaces their bodies name.
/// </summary>
internal static class GeneratorHarness
{
    /// <summary>The usings a consumer project's <c>ImplicitUsings</c> hands every file it compiles.</summary>
    private const string ImplicitUsings =
        """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    /// <summary>The single run a build makes over <paramref name="documents"/>.</summary>
    public static GeneratorRunResult Run(params (string Path, string Text)[] documents) =>
        Run(documents, new Options(new Dictionary<string, string>()));

    /// <summary>The single run a build makes over <paramref name="documents"/>, with its settings.</summary>
    public static GeneratorRunResult Run(
        (string Path, string Text)[] documents,
        AnalyzerConfigOptionsProvider options) =>
        Driver(options, documents.Select(static document => (AdditionalText)new Document(document.Path, document.Text)).ToArray())
            .RunGenerators(Compilation())
            .GetRunResult()
            .Results[0];

    /// <summary>
    /// A driver a test can run twice: <paramref name="trackSteps"/> records why each item ran again,
    /// so a rebuild asserts the cache instead of a fresh emission.
    /// </summary>
    public static GeneratorDriver Driver(
        AnalyzerConfigOptionsProvider? options = null,
        params AdditionalText[] documents) =>
        Driver(options, trackSteps: false, documents);

    public static GeneratorDriver Driver(
        AnalyzerConfigOptionsProvider? options,
        bool trackSteps,
        params AdditionalText[] documents) =>
        CSharpGeneratorDriver.Create(
            generators: [new OpenApiSourceGenerator().AsSourceGenerator()],
            additionalTexts: documents,
            optionsProvider: options ?? new Options(new Dictionary<string, string>()),
            driverOptions: new GeneratorDriverOptions(
                IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: trackSteps));

    /// <summary>
    /// The errors the compiler reports for an anchor project plus every file the run answered — none
    /// when the emitted tree is the client a consumer builds.
    /// </summary>
    public static IReadOnlyList<Diagnostic> Compile(GeneratorRunResult result)
    {
        var compilation = Compilation().AddSyntaxTrees(
            result.GeneratedSources.Select(
                source => CSharpSyntaxTree.ParseText(source.SourceText, path: source.HintName)));

        return compilation
            .GetDiagnostics()
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();
    }

    /// <summary>The text of the one file a run answered under <paramref name="hintName"/>.</summary>
    public static string Text(GeneratorRunResult result, string hintName) =>
        result.GeneratedSources
            .Single(source => source.HintName == hintName)
            .SourceText
            .ToString();

    /// <summary>The compilation a build starts from, holding the anchor type and the implicit usings.</summary>
    public static CSharpCompilation Compilation() =>
        CSharpCompilation.Create(
            "Consumer",
            [
                CSharpSyntaxTree.ParseText(ImplicitUsings),
                CSharpSyntaxTree.ParseText("namespace Consumer; public sealed class Anchor { }"),
            ],
            References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    /// <summary>
    /// Every assembly the running framework ships, which is what a net10.0 consumer's project
    /// references resolve to — <c>HttpClient</c> and <c>JsonSerializer</c> included.
    /// </summary>
    private static IReadOnlyList<MetadataReference> References() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();

    /// <summary>A document a test hands the generator as an additional file.</summary>
    public sealed class Document(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override SourceText GetText(CancellationToken cancellationToken = default) =>
            SourceText.From(text);
    }

    /// <summary>The build properties and per-file metadata a compilation hands a generator.</summary>
    public sealed class Options(
        IReadOnlyDictionary<string, string> properties,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? metadata = null)
        : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(properties);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) =>
            new Values(new Dictionary<string, string>());

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) =>
            new Values(
                metadata is not null && metadata.TryGetValue(textFile.Path, out var values)
                    ? values
                    : new Dictionary<string, string>());

        private sealed class Values(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }
    }
}