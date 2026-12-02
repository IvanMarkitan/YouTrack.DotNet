using System.Text.Json;

namespace YouTrack.DotNet.Sample.Tests;

/// <summary>
/// Loads the canned responses for one scenario from <c>Fixtures/&lt;prefix&gt;/&lt;slug&gt;.json</c>,
/// mirroring the scenario name (<c>issues.search</c> is <c>Fixtures/issues/search.json</c>).
/// </summary>
internal static class Fixtures
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static OfflineYouTrack Load(string scenarioName)
    {
        var relative = Path.Combine(
            "Fixtures",
            scenarioName.Replace('.', Path.DirectorySeparatorChar) + ".json");

        var path = Path.Combine(AppContext.BaseDirectory, relative);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                $"No fixture for scenario '{scenarioName}'. Add '{relative}' to the test project.");
        }

        var fixture = JsonSerializer.Deserialize<ScenarioFixture>(File.ReadAllText(path), Options)
            ?? throw new InvalidOperationException($"Fixture '{relative}' is empty.");

        var track = new OfflineYouTrack();
        foreach (var route in fixture.Routes)
        {
            var responses = route.Responses ?? [];
            var index = 0;

            track.Set(
                new HttpMethod(route.Method),
                route.Path,
                _ =>
                {
                    var body = responses.Count == 0
                        ? string.Empty
                        : responses[Math.Min(index++, responses.Count - 1)].GetRawText();

                    return OfflineYouTrack.Json(route.Status, body);
                });
        }

        return track;
    }

    /// <summary>Every fixture present, as the scenario name its path encodes.</summary>
    public static IReadOnlyList<string> Names()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        if (!Directory.Exists(root))
        {
            return [];
        }

        return Directory
            .EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path))
            .Select(path => path.Replace(Path.DirectorySeparatorChar, '.').Replace(".json", string.Empty))
            .ToList();
    }

    private sealed class ScenarioFixture
    {
        public List<FixtureRoute> Routes { get; set; } = [];
    }

    private sealed class FixtureRoute
    {
        public string Method { get; set; } = "GET";

        public string Path { get; set; } = string.Empty;

        public int Status { get; set; } = 200;

        public List<JsonElement>? Responses { get; set; }
    }
}