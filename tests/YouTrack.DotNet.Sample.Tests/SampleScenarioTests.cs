using YouTrack.DotNet;
using YouTrack.DotNet.Sample.Cli;
using YouTrack.DotNet.Sample.Scenarios;

namespace YouTrack.DotNet.Sample.Tests;

public sealed class SampleScenarioTests
{
    public static TheoryData<string> ScenarioNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var scenario in ScenarioCatalog.All)
            {
                data.Add(scenario.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ScenarioNames))]
    public async Task EveryScenario_RunsThroughTheClientAndTheStub(string name)
    {
        var scenario = ScenarioCatalog.All.Single(candidate => candidate.Name == name);
        var track = Fixtures.Load(name);

        using var http = new HttpClient(track.Handler)
        {
            BaseAddress = new Uri("https://example.test/api/"),
        };
        using var client = new YouTrackClient(http);

        var context = new SampleContext(
            client,
            TextWriter.Null,
            "DEMO",
            CancellationToken.None,
            projectId: "0-0",
            issueId: "1-1");

        await scenario.RunAsync(context);

        Assert.NotEmpty(track.Requests);
    }

    [Fact]
    public void Catalog_IsWellFormed()
    {
        var scenarios = ScenarioCatalog.All;

        Assert.NotEmpty(scenarios);
        Assert.Equal(
            scenarios.Count,
            scenarios.Select(scenario => scenario.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        Assert.All(
            scenarios,
            scenario =>
            {
                Assert.False(string.IsNullOrWhiteSpace(scenario.Name));
                Assert.False(string.IsNullOrWhiteSpace(scenario.Group));
                Assert.False(string.IsNullOrWhiteSpace(scenario.Description));
                Assert.Contains('.', scenario.Name);
            });

        Assert.Contains(scenarios, scenario => scenario.IsMutating);
        Assert.Contains(scenarios, scenario => !scenario.IsMutating);
    }

    [Fact]
    public void Fixtures_MirrorTheCatalog()
    {
        var expected = ScenarioCatalog.All
            .Select(scenario => scenario.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        var actual = Fixtures.Names()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ReadOnlySelection_SkipsMutatingScenarios()
    {
        var selected = SampleOptions.Parse(["--read-only"]).Select(ScenarioCatalog.All);

        Assert.NotEmpty(selected);
        Assert.All(selected, scenario => Assert.False(scenario.IsMutating));
    }

    [Fact]
    public void ScenarioSelection_IsCaseInsensitive()
    {
        var selected = SampleOptions.Parse(["--scenario", "ISSUES.SEARCH"]).Select(ScenarioCatalog.All);

        var scenario = Assert.Single(selected);
        Assert.Equal("issues.search", scenario.Name);
    }

    [Fact]
    public void Catalog_IsPrintedOnlyWhenThereIsNothingToRun()
    {
        Assert.True(SampleOptions.Parse([]).WantsCatalog);
        Assert.True(SampleOptions.Parse(["--list", "--all"]).WantsCatalog);
        Assert.False(SampleOptions.Parse(["--all"]).WantsCatalog);
        Assert.False(SampleOptions.Parse(["--read-only"]).WantsCatalog);
        Assert.False(SampleOptions.Parse(["--group", "Users"]).WantsCatalog);
    }

    [Fact]
    public void SelectionCanBeWrittenInCode()
    {
        var one = SampleOptions.For("issues.search");
        Assert.Equal(SampleMode.Run, one.Mode);
        Assert.Equal("issues.search", Assert.Single(one.Select(ScenarioCatalog.All)).Name);

        var group = SampleOptions.ForGroup("Issues");
        var issues = group.Select(ScenarioCatalog.All);
        Assert.Equal(10, issues.Count);
        Assert.All(issues, scenario => Assert.Equal("Issues", scenario.Group));

        var readOnlyGroup = SampleOptions.ForGroup("Issues", readOnly: true).Select(ScenarioCatalog.All);
        Assert.Equal(4, readOnlyGroup.Count);
        Assert.All(readOnlyGroup, scenario => Assert.False(scenario.IsMutating));

        var readOnly = SampleOptions.Every(readOnly: true).Select(ScenarioCatalog.All);
        Assert.Equal(52, readOnly.Count);
        Assert.All(readOnly, scenario => Assert.False(scenario.IsMutating));
    }

    [Fact]
    public void ProjectCanBeWrittenInCode()
    {
        var named = SampleOptions.For("issues.search", readOnly: true).WithProject("SCRATCH");

        Assert.Equal("SCRATCH", named.Project);
        Assert.True(named.ReadOnly);
        Assert.Equal("issues.search", Assert.Single(named.Select(ScenarioCatalog.All)).Name);
        Assert.Null(SampleOptions.Every().Project);

        var parsed = SampleOptions.Parse(["--project", "OTHER", "--read-only"]);
        Assert.Equal("OTHER", parsed.Project);
        Assert.Equal("SCRATCH", parsed.WithProject("SCRATCH").Project);
        Assert.Equal("OTHER", parsed.Project);
    }
}
