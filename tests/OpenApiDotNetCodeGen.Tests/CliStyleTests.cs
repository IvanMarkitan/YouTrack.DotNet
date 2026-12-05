using OpenApiDotNetCodeGen.Cli;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the column every status line starts with, and the gate that keeps a log plain.</summary>
public sealed class CliStyleTests
{
    [Fact]
    public void Label_FillsTwelveColumnsAndLeavesAWordWithoutASeverityPlain()
    {
        Assert.Equal("error:      ", CliStyle.Label("error", color: false));
        Assert.Equal("warning:    ", CliStyle.Label("warning", color: false));
        Assert.Equal("fixed:      ", CliStyle.Label("fixed", color: false));
        Assert.Equal("spec:       ", CliStyle.Label("spec", color: true));
    }

    [Fact]
    public void Label_PaintsTheWordOnly_SoTheMessageStaysOnTheSameColumn()
    {
        Assert.Equal("\u001b[31merror:\u001b[0m      ", CliStyle.Label("error", color: true));
        Assert.Equal("\u001b[33mwarning:\u001b[0m    ", CliStyle.Label("warning", color: true));
        Assert.Equal("\u001b[32mfixed:\u001b[0m      ", CliStyle.Label("fixed", color: true));
        Assert.Equal("\u001b[31maborted:\u001b[0m    ", CliStyle.Label("aborted", color: true));
        Assert.Equal("\u001b[31minvalid:\u001b[0m    ", CliStyle.Label("invalid", color: true));
    }
}