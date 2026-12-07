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
    /// Rule 2's third clause: a value that stands for a decision is named once, where the decision is
    /// made, and read from that name afterwards. The three the row names are pinned here as the
    /// closed sets those names answer — the media-type rank, the response-status boundary and the
    /// folders a run writes — and then as a scan of the tool's own sources, so a literal that spells
    /// one of them again is a second copy of a decision whether or not it agrees. A literal that
    /// initializers a <c>const</c> is the declaration, not a copy. The schema keyword <c>default</c>
    /// is left out of the scan because a document spells it for a payload too; the status table
    /// below is where the response map's use of it is pinned.
    /// </summary>
    [Fact]
    public void Tools_TakeEachDecisionFromItsNameRatherThanALiteral()
    {
        // The status boundary, as the loader takes it and the linter follows it: an exact 2xx code,
        // the 2XX range in either case, or default. Nothing else is a success the run reads.
        Assert.True(ResponseStatus.IsSelectable("default"));
        Assert.True(ResponseStatus.IsSelectable("2XX"));
        Assert.True(ResponseStatus.IsSelectable("2xx"));
        Assert.True(ResponseStatus.IsSelectable("200"));
        Assert.True(ResponseStatus.IsSelectable("299"));
        Assert.False(ResponseStatus.IsSelectable("199"));
        Assert.False(ResponseStatus.IsSelectable("300"));
        Assert.False(ResponseStatus.IsSelectable("4XX"));
        Assert.False(ResponseStatus.IsSelectable("OK"));
        Assert.False(ResponseStatus.IsSelectable("+200"));
        Assert.False(ResponseStatus.IsSelectable(" 200"));
        Assert.Equal(204, ResponseStatus.SuccessCode("204"));
        Assert.Null(ResponseStatus.SuccessCode("404"));

        // Both readers take that boundary from the one place, so neither can follow a copy of it.
        var readers = Roots()
            .Select(root => (Root: root, Name: Path.GetFileName(root.SyntaxTree.FilePath)))
            .Where(static entry => entry.Name is "SpecLoader.cs" or "SpecLint.cs")
            .ToList();
        Assert.Equal(2, readers.Count);
        Assert.All(
            readers,
            static entry => Assert.Contains(
                entry.Root.DescendantNodes().OfType<IdentifierNameSyntax>(),
                static name => name.Identifier.Text == nameof(ResponseStatus)));

        // The media ranks, as one set whose order is the reading order: a rank that moves is a
        // decision made here rather than a number drifting apart at two comparisons.
        Assert.Equal(
            new[]
            {
                MediaPreference.ConcreteJson, MediaPreference.JsonSuffix, MediaPreference.Wildcard,
                MediaPreference.FormData, MediaPreference.Multipart, MediaPreference.Text,
                MediaPreference.Binary, MediaPreference.Other,
            },
            Enum.GetValues<MediaPreference>());

        // Which representation lands in which rank: the set a document's media map is read against.
        Assert.Equal(
            new[]
            {
                MediaPreference.ConcreteJson, MediaPreference.JsonSuffix, MediaPreference.JsonSuffix,
                MediaPreference.Wildcard, MediaPreference.FormData, MediaPreference.Multipart,
                MediaPreference.Text, MediaPreference.Binary, MediaPreference.Other,
            },
            new[]
            {
                "application/json", "text/json", "application/vnd.acme+json", "*/*",
                "application/x-www-form-urlencoded", "multipart/form-data", "text/plain",
                "application/octet-stream", "application/x-protobuf",
            }.Select(MediaTypes.Rank));

        // The folders a run writes, by name, and then every other spelling of a decided value in
        // the tool's sources. The status boundary's numbers are scanned with them: a range written
        // out again is the same copy as a folder's name written out again.
        Assert.Equal("Models", TreeFolders.Models);
        Assert.Equal("Features", TreeFolders.Features);
        Assert.Equal("Shared", TreeFolders.Shared);
        Assert.Equal("Transport", TreeFolders.Transport);

        // The tool's own sources spell none of them again, and the scan is shown to bite: a scratch
        // tree that copies a folder name reports it, and one that names it once does not.
        Assert.Empty(Copies(Roots()));
        var sent = Assert.Single(Copies(
            [Parsed("internal static class Sent { internal static string Where => \"Features\"; }")]));
        Assert.Equal("scratch.cs:1 \"Features\"", sent);
        Assert.Empty(Copies(
            [Parsed("internal static class Named { internal const string Where = \"Features\"; }")]));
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

    /// <summary>
    /// Rule 2's first two clauses: one method performs one task, and a body stays small enough to read
    /// as that task. The ceiling is measured from the tree rather than chosen, and the longest body is
    /// named so a split that lowers it shows up as a number to lower here, not as prose to revise.
    /// </summary>
    [Fact]
    public void Tools_KeepOneTaskPerMethodWithinAMeasuredCeiling()
    {
        var bodies = Roots()
            .SelectMany(static root => root.DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
            .Where(static method => method.Body is not null)
            .Select(method => (
                Method: method,
                Statements: Statements(method.Body!),
                Depth: Depth(method.Body!)))
            .ToList();

        var over = bodies
            .Where(entry => entry.Statements > StatementCeiling || entry.Depth > NestingCeiling)
            .Select(entry => $"{Place(entry.Method)} {entry.Statements} statement(s), depth {entry.Depth}")
            .ToList();

        Assert.Empty(over);

        // The ceiling is the tree's own maximum, so it falls when a body is split and cannot rise
        // quietly: the longest body is named here rather than left to be discovered again.
        var longest = bodies
            .OrderByDescending(static entry => entry.Statements)
            .ThenBy(static entry => Place(entry.Method), StringComparer.Ordinal)
            .First();
        Assert.Equal(StatementCeiling, longest.Statements);
        Assert.Equal("InitCommand.cs", Path.GetFileName(longest.Method.SyntaxTree.FilePath));
        Assert.Equal("Run", Assert.IsType<MethodDeclarationSyntax>(longest.Method).Identifier.Text);
        Assert.Equal(NestingCeiling, bodies.Max(static entry => entry.Depth));
    }

    /// <summary>
    /// The most statements one body may carry, measured from the tree as the row that added it left
    /// it. A body is split rather than excused: the longest left is <c>InitCommand.Run</c>, the
    /// questionnaire whose twenty answers thread through one body, so the next pass starts from 88.
    /// </summary>
    private const int StatementCeiling = 88;

    /// <summary>
    /// The deepest a statement may nest, counting its method's own block as the first, measured from
    /// the same tree. Splitting the security-shape walk from the requirement it reads took the
    /// maximum from seven, and the schema check's keyword ladder from its descent took it here: six
    /// bodies sit at five, and no body may drift past them.
    /// </summary>
    private const int NestingCeiling = 5;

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
    /// Every literal in <paramref name="roots"/> that spells a value a decision is named by without
    /// being the declaration that names it. A folder a run writes, the range key a success is read
    /// under and the two codes that bound it are each one decision; a literal anywhere else that
    /// reads the same is a second copy of it, whether or not the two still agree.
    /// </summary>
    private static IReadOnlyList<string> Copies(IEnumerable<SyntaxNode> roots)
    {
        var decided = new HashSet<string>(StringComparer.Ordinal)
        {
            TreeFolders.Models,
            TreeFolders.Features,
            TreeFolders.Shared,
            TreeFolders.Transport,
            ResponseStatus.SuccessRange,
        };

        return roots
            .SelectMany(static root => root.DescendantNodes().OfType<LiteralExpressionSyntax>())
            .Where(static literal => !Declares(literal))
            .Where(literal => literal.Kind() switch
            {
                SyntaxKind.StringLiteralExpression => decided.Contains(literal.Token.ValueText),
                SyntaxKind.NumericLiteralExpression => literal.Token.Value is int number &&
                    number is ResponseStatus.FirstSuccess or ResponseStatus.LastSuccess,
                _ => false,
            })
            .Select(static literal => $"{Place(literal)} {literal}")
            .ToList();
    }

    /// <summary>
    /// Whether a literal is the value a declaration gives its name, so the decision is made there,
    /// rather than a copy of a value another file already named.
    /// </summary>
    private static bool Declares(LiteralExpressionSyntax literal)
    {
        if (literal.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator } ||
            declarator.Parent is not VariableDeclarationSyntax { Parent: var owner })
        {
            return false;
        }

        return owner switch
        {
            FieldDeclarationSyntax field => field.Modifiers.Any(SyntaxKind.ConstKeyword) ||
                (field.Modifiers.Any(SyntaxKind.StaticKeyword) &&
                    field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)),
            LocalDeclarationStatementSyntax local => local.IsConst,
            _ => false,
        };
    }

    /// <summary>A scratch tree parsed as C#, named so a reported place reads like a file's.</summary>
    private static SyntaxNode Parsed(string source) =>
        CSharpSyntaxTree.ParseText(source, path: "scratch.cs").GetRoot();

    /// <summary>
    /// How many statements a body performs: every statement under it that is not itself a block, so a
    /// nested <c>if</c> counts once and the statements it guards count on their own.
    /// </summary>
    private static int Statements(SyntaxNode body) =>
        body.DescendantNodes()
            .OfType<StatementSyntax>()
            .Count(static statement => statement is not BlockSyntax);

    /// <summary>
    /// How deeply a body nests: the most blocks one of its statements sits inside, counting the
    /// body's own block as the first.
    /// </summary>
    private static int Depth(SyntaxNode body) =>
        body.DescendantNodes()
            .OfType<StatementSyntax>()
            .Where(static statement => statement is not BlockSyntax)
            .Select(static statement => statement.Ancestors().OfType<BlockSyntax>().Count())
            .DefaultIfEmpty(0)
            .Max();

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
    /// seven — <c>SpecLint.CheckUnsupported</c>, <c>SpecLoader.ReadOperation</c> and
    /// <c>SpecLoader.ReadVerbs</c>. Raised from 75
    /// by the tuple pass: <c>SpecLoader.RegisterTupleItems</c> and <c>RegisterTupleTail</c> each
    /// take the draft, the schema, the pointer and the stem a position is named from. Raised again
    /// by the webhook pass: <c>SpecLoader.ReadVerbs</c> reads a path's verbs and a webhook's alike,
    /// so it takes the pointer they are written at and whether a <c>$ref</c> was followed; and
    /// lowered by the encoding pass, where a multipart part now carries its own name and writes its
    /// headers from it, so <c>MultipartBodyWriter.Add</c> no longer takes one. Raised by the
    /// security-scheme pass: <c>ProjectScaffolder.Constant</c> writes one documented constant from
    /// the body it appends to, the member's name, its summary and the literal the document states.
    /// </summary>
    private const int EngineWideSignatures = 78;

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