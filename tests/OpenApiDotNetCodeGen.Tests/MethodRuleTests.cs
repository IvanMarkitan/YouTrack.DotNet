using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards <c>methodRule.md</c> over the generator's own methods: no <c>out</c> or <c>ref</c>
/// parameter, no blocking wait, no catch block that swallows what it caught, and an <c>Async</c>
/// suffix on every name that answers a task — there and in a freshly generated tree. Each file is
/// parsed as C#, so a word inside an emitted template's text or a doc comment is never read as the
/// tool's own code.
/// </summary>
public sealed class MethodRuleTests
{
    [Fact]
    public void Tools_DeclareNeitherAnOutNorARefParameter()
    {
        var offenders = Roots()
            .SelectMany(root => Parameters(root)
                .Where(parameter => parameter.Modifiers.Any(static modifier =>
                    modifier.IsKind(SyntaxKind.OutKeyword) || modifier.IsKind(SyntaxKind.RefKeyword)))
                .Select(parameter => $"{Place(parameter)} parameter '{parameter.Identifier.Text}'"))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Tools_BlockOnNoWaitingMemberOrCall()
    {
        var offenders = Roots()
            .SelectMany(root => root
                .DescendantNodes()
                .Where(static node => Blocking(node) is not null)
                .Select(node => $"{Place(node)} {Blocking(node)}"))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Tools_SwallowNoException()
    {
        var offenders = Roots()
            .SelectMany(root => root
                .DescendantNodes()
                .OfType<CatchClauseSyntax>()
                .Where(static clause => clause.Block.Statements.Count == 0)
                .Select(clause => $"{Place(clause)} empty catch"))
            .ToList();

        Assert.Empty(offenders);
    }

    /// <summary>
    /// Rule 1's two clauses over both halves of the tool. Every name that answers a task ends
    /// <c>Async</c>: in the tool's own sources, and in a tree a run just generated rather than the
    /// checked-in <c>src/</c>, which a regeneration could leave a version behind. The other clause,
    /// that a name says the action, leaves a helper that answers a value rather than performs a task
    /// alone — <c>Given</c>, <c>Root</c> and <c>Verb</c> sit at the command tree's edge — so those are
    /// named here and pinned as non-awaitable rather than left to prose.
    /// </summary>
    [Fact]
    public void BothTrees_EndEveryAwaitableNameWithAsync()
    {
        var signatures = Roots().SelectMany(Signatures).ToArray();
        var tools = signatures
            .Where(static signature => Awaitable(signature.Return))
            .ToArray();

        // The engine answers two tasks, so a sweep that found none cannot pass as a clean tree.
        Assert.True(tools.Length >= 2, $"{tools.Length} awaitable method(s) found under tools/.");
        Assert.Empty(tools
            .Where(static signature => !signature.Name.EndsWith("Async", StringComparison.Ordinal))
            .Select(static signature => $"{signature.Place} '{signature.Name}' answers a task without Async"));

        string[] valueAnswering = ["Given", "Root", "Verb"];
        var helpers = signatures
            .Where(signature => valueAnswering.Contains(signature.Name, StringComparer.Ordinal))
            .ToArray();
        Assert.Equal(valueAnswering, helpers.Select(static helper => helper.Name).Distinct().Order(StringComparer.Ordinal));
        Assert.Empty(helpers
            .Where(static helper => Awaitable(helper.Return))
            .Select(static helper => $"{helper.Place} '{helper.Name}' answers a value but is awaitable"));

        var root = Scratch();
        try
        {
            var specPath = Path.Combine(root, "openapi.json");
            File.WriteAllText(specPath, EmittedSpec);
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "Acme.Sdk"),
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // One group, so the surface is the two files it writes - <Group>Client.cs and <Group>Api.cs
            // - each carrying the two operations, and the endpoints, context and root interface are
            // left alone.
            var files = new[] { "Client", "Api" }
                .SelectMany(kind => Directory.EnumerateFiles(
                        Path.Combine(root, "Acme.Sdk", "Features"),
                        $"*{kind}.cs",
                        SearchOption.AllDirectories)
                    .Where(path =>
                        Path.GetFileNameWithoutExtension(path) ==
                        Path.GetFileName(Path.GetDirectoryName(path)) + kind))
                .OrderBy(static path => path, StringComparer.Ordinal)
                .Select(static path => (
                    Name: Path.GetFileName(path),
                    Methods: Signatures(CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path).GetRoot())
                        .ToArray()))
                .ToArray();

            Assert.Equal(2, files.Length);
            Assert.All(files, static file => Assert.Equal(2, file.Methods.Length));

            var emitted = files.SelectMany(static file => file.Methods).ToArray();
            Assert.Empty(emitted
                .Where(static method => !method.Name.EndsWith("Async", StringComparison.Ordinal))
                .Select(static method => $"{method.Place} '{method.Name}' answers a task without Async"));
            Assert.Empty(emitted
                .Where(static method => !method.Return.StartsWith("Task<ApiResponse<", StringComparison.Ordinal))
                .Select(static method => $"{method.Place} '{method.Name}' returns '{method.Return}'"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static IEnumerable<ParameterSyntax> Parameters(SyntaxNode root) =>
        root
            .DescendantNodes()
            .Select(static node => node switch
            {
                BaseMethodDeclarationSyntax method => method.ParameterList,
                LocalFunctionStatementSyntax local => local.ParameterList,
                _ => null,
            })
            .OfType<ParameterListSyntax>()
            .SelectMany(static list => list.Parameters);

    /// <summary>
    /// The blocking shape a node spells, or <see langword="null"/>. <c>GetResult</c> counts only when
    /// it reads a <c>GetAwaiter()</c> chain, so the command line's own <c>GetResult(option)</c> is
    /// not read as a wait.
    /// </summary>
    private static string? Blocking(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax call => BlockingCall(call),
        MemberAccessExpressionSyntax { Name.Identifier.Text: "Result" } read
            when read.Parent is not InvocationExpressionSyntax => $"'{read}'",
        _ => null,
    };

    private static string? BlockingCall(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.Text: "Wait" } => $"'{call}'",
        MemberAccessExpressionSyntax
        {
            Expression: InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "GetAwaiter" },
            },
        } => $"'{call}'",
        _ => null,
    };

    /// <summary>The three projects' own sources, parsed, in ordinal order.</summary>
    private static IEnumerable<SyntaxNode> Roots() =>
        Directory
            .EnumerateFiles(Path.Combine(Root(), "tools"), "*.cs", SearchOption.AllDirectories)
            .Where(static path =>
                !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .OrderBy(static path => path, StringComparer.Ordinal)
            .Select(static path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path).GetRoot());

    /// <summary>
    /// Every method and local function a tree declares, with the name it gives, the type it answers
    /// and where it sits.
    /// </summary>
    private static IEnumerable<(string Name, string Return, string Place)> Signatures(SyntaxNode root) =>
        root
            .DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Select(static method => (method.Identifier.Text, method.ReturnType.ToString(), Place(method)))
            .Concat(root
                .DescendantNodes()
                .OfType<LocalFunctionStatementSyntax>()
                .Select(static local => (local.Identifier.Text, local.ReturnType.ToString(), Place(local))));

    /// <summary>
    /// Whether a written return type answers a task, so the name has to end <c>Async</c>. Read from
    /// the syntax rather than the semantic model, so a type the run has not compiled still counts.
    /// </summary>
    private static bool Awaitable(string returnType)
    {
        var name = returnType.TrimEnd('?');
        var generic = name.IndexOf('<');
        if (generic >= 0)
        {
            name = name[..generic];
        }

        return name[(name.LastIndexOf('.') + 1)..] is "Task" or "ValueTask" or "IAsyncEnumerable";
    }

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "generator-method-rule-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string Place(SyntaxNode node) =>
        $"{Path.GetFileName(node.SyntaxTree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";

    /// <summary>
    /// One group and two operations — a GET with a path parameter and a POST with a body — so the
    /// emitted tree has a client and an interface with two methods each.
    /// </summary>
    private const string EmittedSpec =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Acme", "version": "1.0.0" },
          "paths": {
            "/items/{id}": {
              "get": {
                "operationId": "getItem",
                "tags": [ "Items" ],
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Item" } }
                    }
                  }
                }
              }
            },
            "/items": {
              "post": {
                "operationId": "createItem",
                "tags": [ "Items" ],
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Item" } }
                  }
                },
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Item" } }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Item": { "type": "object", "properties": { "name": { "type": "string" } } }
            }
          }
        }
        """;

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}