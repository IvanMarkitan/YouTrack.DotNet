using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards <c>methodRule.md</c> over the generator's own methods: no <c>out</c> or <c>ref</c>
/// parameter, no blocking wait, and no catch block that swallows what it caught. Each file is parsed
/// as C#, so a word inside an emitted template's text or a doc comment is never read as the tool's
/// own code.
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

    private static string Place(SyntaxNode node) =>
        $"{Path.GetFileName(node.SyntaxTree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}