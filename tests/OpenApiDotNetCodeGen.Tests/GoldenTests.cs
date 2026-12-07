using System.Runtime.CompilerServices;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// The brief asks for a sample OpenAPI snippet beside its exact generated C#, and an assertion on a
/// handful of lines is not that. This test compares whole files instead: one small document, the
/// model, the client slice and the DI extension it produces, checked in as the bytes a run writes.
/// </summary>
public sealed class GoldenTests
{
    /// <summary>The files the snippet produces, relative to the folder the run wrote them in.</summary>
    private static readonly string[] Compared =
    [
        Path.Combine("Library.Contracts", "Models", "Responses", "Document.cs"),
        Path.Combine("Library.Sdk", "Features", "Documents", "DocumentsClient.cs"),
        Path.Combine("Library.Sdk", "LibraryServiceCollectionExtensions.cs"),
    ];

    [Fact]
    public void Generate_MatchesTheCheckedInSnippetOutput()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "openaidotnetcodegen-tests",
            Guid.NewGuid().ToString("N"));
        try
        {
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = Path.Combine(Golden(), "documents.json"),
                SdkDirectory = Path.Combine(root, "Library.Sdk"),
                ContractsDirectory = Path.Combine(root, "Library.Contracts"),
                Namespace = "Library.Sdk",
                ContractsNamespace = "Library.Contracts",
                ClientClassName = "LibraryClient",
                ApiInterfaceName = "ILibraryApi",
                ServiceName = "Library",
                FallbackBaseUrl = "https://library.test/api/",
                ModelDomains = "flat",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // A golden that is missing from disk would leave the loop below with nothing to compare,
            // so the set of expected files is pinned before any of them is read. When a change moves
            // the emitted shape on purpose, copy the regenerated files back over these and read the
            // diff: that diff is the review, and this assertion keeps it from growing silently.
            Assert.Equal(
                Compared,
                Directory
                    .GetFiles(Expected(), "*.cs", SearchOption.AllDirectories)
                    .Select(path => Path.GetRelativePath(Expected(), path))
                    .Order(StringComparer.Ordinal));

            foreach (var relative in Compared)
            {
                Assert.Equal(
                    Lines(File.ReadAllText(Path.Combine(Expected(), relative))),
                    Lines(File.ReadAllText(Path.Combine(root, relative))));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// One line ending on both sides, so a checkout that stores the golden with LF compares equal to
    /// the CRLF a run writes; any other difference stays a difference.
    /// </summary>
    private static string Lines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Golden([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "Golden");

    private static string Expected() => Path.Combine(Golden(), "expected");
}