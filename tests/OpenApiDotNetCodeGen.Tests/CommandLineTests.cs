using OpenApiDotNetCodeGen.Cli;
using CommandLine = OpenApiDotNetCodeGen.Cli.Cli;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Pins the command line tree itself: the four verbs exist as commands, the generate shape sits on
/// the root as well as on its verb, and an invocation is dispatched by what the parser read rather
/// than by the first raw token.
/// </summary>
public sealed class CommandLineTests
{
    [Fact]
    public void Root_CarriesTheGenerateShapeAndTheFourVerbs()
    {
        Assert.Equal(
            ["generate", "init", "validate", "refresh"],
            CommandLine.Root.Subcommands.Select(static command => command.Name));

        // A bare run is the generate shape, so its positionals and options live on the root too.
        Assert.Equal(3, CommandLine.Root.Arguments.Count);
        Assert.Contains(CommandLine.GenerateShape.Namespace, CommandLine.Root.Options);
        Assert.Contains(CommandLine.GenerateShape.Namespace, CommandLine.GenerateVerb.Options);
        Assert.Contains(CommandLine.InitShape.Yes, CommandLine.InitVerb.Options);
        Assert.Contains(CommandLine.ValidateShape.Spec, CommandLine.ValidateVerb.Arguments);
        Assert.Contains(CommandLine.RefreshShape.Url, CommandLine.RefreshVerb.Options);
    }

    [Fact]
    public void Parse_ReadsTheOptionThroughEitherTheRootOrItsVerb()
    {
        Assert.Equal(
            "Acme",
            CommandLine.Root.Parse(["--namespace", "Acme"]).GetValue(CommandLine.GenerateShape.Namespace));
        Assert.Equal(
            "Acme",
            CommandLine.GenerateVerb.Parse(["--namespace", "Acme"]).GetValue(CommandLine.GenerateShape.Namespace));
        Assert.Equal(
            "pets.json",
            CommandLine.Root.Parse(["pets.json"]).GetValue(CommandLine.GenerateShape.Spec));
    }

    [Fact]
    public void Invoke_NamesTheVerbTheParseFound()
    {
        var bare = CommandLine.Invoke(["pets.json", "--no-scaffold"], TextWriter.Null);

        Assert.Equal("generate", bare.Command);
        Assert.Equal(["pets.json", "--no-scaffold"], bare.Arguments);
        Assert.Null(bare.ExitCode);

        var verb = CommandLine.Invoke(["generate", "pets.json"], TextWriter.Null);

        Assert.Equal("generate", verb.Command);
        Assert.Equal(["pets.json"], verb.Arguments);

        Assert.Equal("init", CommandLine.Invoke(["init", "--yes", "."], TextWriter.Null).Command);
        Assert.Equal("validate", CommandLine.Invoke(["validate", "pets.json"], TextWriter.Null).Command);
        Assert.Equal("refresh", CommandLine.Invoke(["refresh", "--url", "https://example.test"], TextWriter.Null).Command);
    }

    [Fact]
    public void Invoke_HelpPrintsTheUsageTextAndSucceeds()
    {
        var output = new StringWriter();

        var help = CommandLine.Invoke(["--help"], output);

        Assert.Equal(0, help.ExitCode);
        Assert.Equal(Usage.Text, output.ToString().TrimEnd('\r', '\n'));
    }

    [Fact]
    public void Invoke_LeavesTheVerbsOwnHelpToIt()
    {
        // init and refresh answer -h with help of their own, which is longer than the shared block.
        var init = CommandLine.Invoke(["init", "-h"], TextWriter.Null);

        Assert.Equal("init", init.Command);
        Assert.Equal(["-h"], init.Arguments);
        Assert.Equal("refresh", CommandLine.Invoke(["refresh", "--help"], TextWriter.Null).Command);
    }
}