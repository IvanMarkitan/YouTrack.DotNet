using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using OpenApiDotNetCodeGen.Cli;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards <c>methodRule.md</c> over the generator's own methods: no <c>out</c> or <c>ref</c>
/// parameter, no blocking wait, no catch block that swallows what it caught, no signature wider than
/// three parameters unless the count of the remainder is pinned here, and an <c>Async</c> suffix on
/// every name that answers a task — there and in a freshly generated tree. Each file is parsed as C#,
/// so a word inside an emitted template's text or a doc comment is never read as the tool's own code.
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
    /// Rule 3's first clause over both halves of the tool. A public boundary answers the argument it
    /// cannot work with before any stage reads it: the library's entry points throw for a null
    /// argument and report a run that named no document as a failure, the three doors into a
    /// project's saved answers refuse a blank folder or file, and the value a parse can present —
    /// a document with no name — stays a failure rather than a throw. The emitted half is read from a
    /// run just made rather than the checked-in <c>src/</c>, so a regeneration that dropped
    /// <c>ArgumentNullException.ThrowIfNull</c> from the client fails here.
    /// </summary>
    [Fact]
    public async Task BothTrees_GuardAnArgumentBeforeTheyReadIt()
    {
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(
            () => CodeGenerator.Generate(null!)).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(
            () => CodeGenerator.GenerateText(null!, EmittedSpec)).ParamName);
        Assert.Equal("text", Assert.Throws<ArgumentNullException>(
            () => CodeGenerator.GenerateText(
                new GenerationOptions { SpecPath = "openapi.json", SdkDirectory = "sdk" },
                null!)).ParamName);
        Assert.Equal("request", Assert.Throws<ArgumentNullException>(
            () => CodeGenerator.GenerateText((TextGenerationRequest)null!)).ParamName);
        Assert.Equal("url", (await Assert.ThrowsAsync<ArgumentException>(
            () => RefreshService.RefreshAsync(" ", "specs"))).ParamName);
        Assert.Equal("specsDirectory", (await Assert.ThrowsAsync<ArgumentException>(
            () => RefreshService.RefreshAsync("https://acme.test/openapi.json", " "))).ParamName);

        Assert.Equal("root", Assert.Throws<ArgumentException>(() => ProjectDefaults.Find(" ")).ParamName);
        Assert.Equal("path", Assert.Throws<ArgumentException>(() => ProjectDefaults.Read(" ")).ParamName);
        Assert.Equal("path", Assert.Throws<ArgumentException>(() => new ProjectDefaults().Write(" ")).ParamName);

        // A run that names no document is a value the caller can present, so it is answered rather
        // than thrown - and answered before a stage resolves a blank path against the working folder.
        var unnamed = CodeGenerator.Generate(new GenerationOptions
        {
            SpecPath = " ",
            SdkDirectory = "sdk",
            ContractsDirectory = "contracts",
        });
        Assert.Equal(GenerationStatus.Failed, unnamed.Status);
        Assert.Contains("no document was named", unnamed.Failure!.Message, StringComparison.Ordinal);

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

            var client = Path.Combine(root, "Acme.Sdk", "Features", "Items", "ItemsClient.cs");
            Assert.True(File.Exists(client), $"no client at '{client}'");
            var methods = CSharpSyntaxTree.ParseText(File.ReadAllText(client), path: client)
                .GetRoot()
                .DescendantNodes()
                .OfType<MethodDeclarationSyntax>()
                .ToArray();

            // The POST carries a body and the GET does not, so one guard is the whole tree's worth.
            var guards = Guards(methods).ToArray();
            var guard = Assert.Single(guards);
            Assert.Equal("CreateItemAsync", guard.Method.Identifier.Text);
            Assert.Contains(
                guard.Argument,
                guard.Method.ParameterList.Parameters.Select(static parameter => parameter.Identifier.Text));
            var content = guard.Method
                .DescendantNodes()
                .OfType<AssignmentExpressionSyntax>()
                .First(static assignment => assignment.Left.ToString() == "request.Content");
            Assert.True(
                guard.Position < content.SpanStart,
                $"{Place(guard.Method)} guards '{guard.Argument}' after it builds the message");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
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

    /// <summary>
    /// Rule 1's third clause over both halves of the tool: a signature takes three parameters or
    /// fewer, and a wider set arrives as one record. The six the engine grouped are
    /// <c>GenerateText</c>'s eight plain values, the scaffolder's fourteen-value pass and its
    /// project file, the runtime render that feeds it, the planner's factory and one <c>allOf</c>
    /// walk. What is left is pinned rather than described: the counts below are the road left, so
    /// grouping one more lowers the number here, and a method that grows a fourth parameter fails by
    /// name until it is grouped or the number is deliberately raised. The transport tail —
    /// <c>configureRequest</c> and <c>cancellationToken</c> — is not a document-supplied argument, so
    /// the emitted count drops the last two parameters first and checks that is what they are.
    /// </summary>
    [Fact]
    public void BothTrees_TakeASignatureWiderThanThreeAsOneRecord()
    {
        var engine = Roots()
            .SelectMany(Arity)
            .Where(static signature => signature.Count > 3)
            .Select(static signature => $"{signature.Place} '{signature.Name}' takes {signature.Count}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            engine.Length == EngineWideSignatures,
            $"{engine.Length} method(s) under tools/ take more than three parameters, pinned at " +
            $"{EngineWideSignatures}; rule 1 groups a wider set into one record: {string.Join("; ", engine)}");

        var root = Scratch();
        try
        {
            var specPath = Path.Combine(root, "openapi.json");
            File.WriteAllText(specPath, WideSpec);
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

            var emitted = new[] { "Client", "Api" }
                .SelectMany(kind => Directory.EnumerateFiles(
                        Path.Combine(root, "Acme.Sdk", "Features"),
                        $"*{kind}.cs",
                        SearchOption.AllDirectories)
                    .Where(path =>
                        Path.GetFileNameWithoutExtension(path) ==
                        Path.GetFileName(Path.GetDirectoryName(path)) + kind))
                .SelectMany(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>())
                .ToArray();

            // The tail is the last two arguments of every emitted method, so the count that follows
            // reads what the document supplied and nothing else.
            Assert.All(
                emitted,
                static method => Assert.Equal(
                    ["configureRequest", "cancellationToken"],
                    method.ParameterList.Parameters
                        .Skip(method.ParameterList.Parameters.Count - 2)
                        .Select(static parameter => parameter.Identifier.Text)));

            var wide = emitted
                .Select(method => (Method: method, Supplied: method.ParameterList.Parameters.Count - 2))
                .Where(static entry => entry.Supplied > 3)
                .ToArray();

            Assert.True(
                wide.Length == EmittedWideSignatures,
                $"{wide.Length} emitted method(s) take more than three document-supplied parameters, " +
                $"pinned at {EmittedWideSignatures}: {string.Join("; ", wide.Select(static entry =>
                    $"{Path.GetFileName(entry.Method.SyntaxTree.FilePath)} '{entry.Method.Identifier.Text}' " +
                    $"takes {entry.Supplied}"))}");

            // Five is what the document supplies to the one operation the pinned spec holds, and a
            // pass that groups it lowers both numbers above rather than passing this one silently.
            Assert.All(wide, static entry => Assert.Equal(EmittedSuppliedArguments, entry.Supplied));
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
    /// Every <c>ArgumentNullException.ThrowIfNull</c> call a tree makes, with the argument it reads
    /// and where the call sits, so a fact can check a generated client the way a caller meets it.
    /// </summary>
    private static IEnumerable<(MethodDeclarationSyntax Method, string Argument, int Position)> Guards(
        IEnumerable<MethodDeclarationSyntax> methods) =>
        methods
            .SelectMany(static method => method
                .DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Where(static call => call.Expression is MemberAccessExpressionSyntax
                {
                    Expression: IdentifierNameSyntax { Identifier.Text: "ArgumentNullException" },
                    Name.Identifier.Text: "ThrowIfNull",
                } && call.ArgumentList.Arguments.Count == 1)
                .Select(call => (method, Argument: call.ArgumentList.Arguments[0].Expression.ToString(), Position: call.SpanStart)));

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
    /// Every method and local function a tree declares, with the number of parameters it takes and
    /// where it sits.
    /// </summary>
    private static IEnumerable<(string Name, int Count, string Place)> Arity(SyntaxNode root) =>
        root
            .DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Select(static method => (method.Identifier.Text, method.ParameterList.Parameters.Count, Place(method)))
            .Concat(root
                .DescendantNodes()
                .OfType<LocalFunctionStatementSyntax>()
                .Select(static local => (local.Identifier.Text, local.ParameterList.Parameters.Count, Place(local))));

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

    /// <summary>
    /// The signatures over three parameters the tool's own sources still carry. It counts every
    /// method and local function under <c>tools/</c> after the grouping pass, and the widest is
    /// seven — <c>SpecLint.CheckUnsupported</c> and <c>SpecLoader.ReadOperation</c>.
    /// </summary>
    private const int EngineWideSignatures = 75;

    /// <summary>
    /// The emitted methods the pinned document supplies more than three arguments to: one operation,
    /// written once in the client and once in the interface.
    /// </summary>
    private const int EmittedWideSignatures = 2;

    /// <summary>
    /// What the one wide operation supplies — two path ids, a body and two query parameters. The
    /// emitter groups query and header parameters at four, so two stay direct arguments.
    /// </summary>
    private const int EmittedSuppliedArguments = 5;

    /// <summary>
    /// One group and one operation whose document supplies five arguments — two path ids, a body and
    /// two query parameters — which is the widest an emitted signature reaches before the transport
    /// tail adds the hook and the token.
    /// </summary>
    private const string WideSpec =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Acme", "version": "1.0.0" },
          "paths": {
            "/items/{id}/parts/{partId}": {
              "post": {
                "operationId": "addPart",
                "tags": [ "Items" ],
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } },
                  { "name": "partId", "in": "path", "required": true, "schema": { "type": "string" } },
                  { "name": "fields", "in": "query", "schema": { "type": "string" } },
                  { "name": "top", "in": "query", "schema": { "type": "integer", "format": "int32" } }
                ],
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Part" } }
                  }
                },
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Part" } }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Part": { "type": "object", "properties": { "name": { "type": "string" } } }
            }
          }
        }
        """;

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}