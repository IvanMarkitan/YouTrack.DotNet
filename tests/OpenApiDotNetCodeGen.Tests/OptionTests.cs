namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the absent-or-present value the options read, where empty is not absence.</summary>
public sealed class OptionTests
{
    [Fact]
    public void Some_CarriesAnEmptyValueAsPresent()
    {
        var option = Option<string>.Some(string.Empty);

        Assert.True(option.IsSome);
        Assert.False(option.IsNone);
        Assert.Equal(string.Empty, option.OrElse("fallback"));
    }

    [Fact]
    public void None_FallsBackOnlyWhenAsked()
    {
        var option = Option<string>.None;

        Assert.True(option.IsNone);
        Assert.Equal("fallback", option.OrElse("fallback"));
        Assert.Equal("absent", option.Match(static _ => "present", static () => "absent"));
    }

    [Fact]
    public void From_ReadsNullAsAbsentAndAnEmptyStringAsPresent()
    {
        Assert.True(Option<string>.From(null).IsNone);
        Assert.Equal("fallback", Option<string>.From(null).OrElse("fallback"));
        Assert.Equal(string.Empty, Option<string>.From(string.Empty).OrElse("fallback"));
    }

    [Fact]
    public void Map_CarriesAbsenceThrough()
    {
        var mapped = Option<string>.Some("acme;client").Map(static tags => tags.ToUpperInvariant());
        var absent = Option<string>.From(null).Map(static tags => tags.ToUpperInvariant());

        Assert.Equal("ACME;CLIENT", mapped.OrElse("none"));
        Assert.True(absent.IsNone);
    }

    [Fact]
    public void Some_RefusesNull()
    {
        Assert.Throws<ArgumentNullException>(() => Option<string>.Some(null!));
    }
}