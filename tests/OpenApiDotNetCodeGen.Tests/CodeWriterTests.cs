namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the line builder: every operation answers a new writer and leaves the old one alone.</summary>
public sealed class CodeWriterTests
{
    [Fact]
    public void WithLine_AnswersANewWriterAndLeavesTheOriginalEmpty()
    {
        var empty = CodeWriter.Empty;

        var line = empty.WithLine("public static class Example");

        Assert.Empty(empty.Lines);
        Assert.Equal("public static class Example\n", line.Text);
    }

    [Fact]
    public void WithBlock_IndentsTheBodyAndClosesTheBrace()
    {
        var writer = CodeWriter.Empty.WithBlock("public static class Example", body => body.WithLine("int x;"));

        Assert.Equal("public static class Example\n{\n    int x;\n}\n", writer.Text);
    }

    [Fact]
    public void WithLine_AnEmptyLineCarriesNoSpaces()
    {
        var writer = CodeWriter.Empty.WithIndent().WithLine().WithLine("int x;");

        Assert.Equal("\n    int x;\n", writer.Text);
    }
}