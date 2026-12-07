using OpenApiDotNetCodeGen.Cli;
using CommandLine = OpenApiDotNetCodeGen.Cli.Cli;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Pins the command line tree itself: the four verbs exist as commands, the generate shape sits on
/// the root as well as on its verb, an invocation is dispatched by what the parser read rather than
/// by the first raw token, and each verb answers with help of its own.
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
        Assert.Contains(CommandLine.GenerateShape.Url, CommandLine.Root.Options);
        Assert.Contains(CommandLine.GenerateShape.Url, CommandLine.GenerateVerb.Options);
        Assert.Contains(CommandLine.InitShape.Yes, CommandLine.InitVerb.Options);
        Assert.Contains(CommandLine.ValidateShape.Document, CommandLine.ValidateVerb.Arguments);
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
        Assert.Equal("help", help.Command);
        Assert.Equal(Usage.Text, output.ToString().TrimEnd('\r', '\n'));
    }

    [Theory]
    [InlineData("generate")]
    [InlineData("init")]
    [InlineData("validate")]
    [InlineData("refresh")]
    public void Invoke_PrintsTheHelpOfTheVerbItReached(string verb)
    {
        var output = new StringWriter();

        var help = CommandLine.Invoke([verb, "--help"], output);

        Assert.Equal(0, help.ExitCode);
        Assert.Equal("help", help.Command);
        Assert.Equal(Usage.For(verb), output.ToString().TrimEnd('\r', '\n'));
    }

    [Fact]
    public void VerbHelp_ListsThatVerbsOptionsAndNoOthers()
    {
        // A verb's block is built from its own shape, so an option another verb takes cannot appear.
        foreach (var option in CommandLine.GenerateShape.Arity.Keys)
        {
            Assert.Contains(option, Usage.Generate);
        }

        foreach (var option in CommandLine.InitShape.Arity.Keys)
        {
            Assert.Contains(option, Usage.Init);
        }

        foreach (var option in CommandLine.RefreshShape.Arity.Keys)
        {
            Assert.Contains(option, Usage.Refresh);
        }

        Assert.DoesNotContain("--namespace", Usage.Refresh);
        Assert.DoesNotContain("--package-version", Usage.Refresh);
        Assert.DoesNotContain("--namespace", Usage.Validate);
        Assert.DoesNotContain("--url", Usage.Validate);
        Assert.DoesNotContain("--specs", Usage.Generate);
        Assert.DoesNotContain("--yes", Usage.Generate);
    }

    [Fact]
    public void NoPositionalArgument_IsNamedTwiceBetweenVerbs()
    {
        // The root carries the generate positionals for a bare run, so it is not one of the verbs
        // here; a name two verbs share would make their usage lines ambiguous.
        var names = new[]
            {
                CommandLine.GenerateVerb, CommandLine.InitVerb, CommandLine.ValidateVerb, CommandLine.RefreshVerb,
            }
            .SelectMany(static command => command.Arguments.Select(static argument => argument.Name))
            .ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("document", names);
        Assert.DoesNotContain("spec", names.GetRange(3, names.Count - 3));
    }
}