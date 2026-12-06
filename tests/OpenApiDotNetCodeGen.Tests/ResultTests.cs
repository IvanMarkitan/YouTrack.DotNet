namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the result a stage answers instead of throwing a failure it expects.</summary>
public sealed class ResultTests
{
    private enum Oops
    {
        Unreadable,
    }

    [Fact]
    public void Ok_CarriesItsValue()
    {
        var result = Result<int, Oops>.Ok(7);

        Assert.True(result.Succeeded);
        Assert.False(result.Failed);
        Assert.Equal(7, result.Value);
    }

    [Fact]
    public void Fail_CarriesItsFailure()
    {
        var result = Result<int, Oops>.Fail(Oops.Unreadable);

        Assert.True(result.Failed);
        Assert.False(result.Succeeded);
        Assert.Equal(Oops.Unreadable, result.Failure);
    }

    [Fact]
    public void Map_RunsOnlyWhenTheResultSucceeded()
    {
        var mapped = Result<int, Oops>.Ok(2).Map(static value => value * 3);
        var skipped = Result<int, Oops>.Fail(Oops.Unreadable).Map(static value => value * 3);

        Assert.Equal(6, mapped.Value);
        Assert.Equal(Oops.Unreadable, skipped.Failure);
    }

    [Fact]
    public void Bind_ChainsAStepAndStopsAtTheFirstFailure()
    {
        static Result<int, Oops> Half(int value) =>
            value % 2 == 0
                ? Result<int, Oops>.Ok(value / 2)
                : Result<int, Oops>.Fail(Oops.Unreadable);

        var twice = Result<int, Oops>.Ok(8).Bind(Half).Bind(Half);
        var stopped = Result<int, Oops>.Ok(3).Bind(Half).Bind(Half);

        Assert.Equal(2, twice.Value);
        Assert.Equal(Oops.Unreadable, stopped.Failure);
    }

    [Fact]
    public void Match_ReadsWhicheverCaseTheResultHolds()
    {
        var ok = Result<int, Oops>.Ok(4).Match(static value => $"value {value}", static _ => "failed");
        var failed = Result<int, Oops>.Fail(Oops.Unreadable)
            .Match(static value => $"value {value}", static failure => $"failed {failure}");

        Assert.Equal("value 4", ok);
        Assert.Equal("failed Unreadable", failed);
    }

    [Fact]
    public void MapFailure_RephrasesOnlyTheFailure()
    {
        var failed = Result<int, Oops>.Fail(Oops.Unreadable)
            .MapFailure(static failure => $"{failure} while reading");
        var succeeded = Result<int, Oops>.Ok(5)
            .MapFailure(static failure => $"{failure} while reading");

        Assert.Equal("Unreadable while reading", failed.Failure);
        Assert.Equal(5, succeeded.Value);
    }

    [Fact]
    public void Value_AndFailure_ThrowWhenReadFromTheOtherCase()
    {
        var failed = Result<int, Oops>.Fail(Oops.Unreadable);
        var succeeded = Result<int, Oops>.Ok(1);

        Assert.Throws<InvalidOperationException>(() => _ = failed.Value);
        Assert.Throws<InvalidOperationException>(() => _ = succeeded.Failure);
    }
}