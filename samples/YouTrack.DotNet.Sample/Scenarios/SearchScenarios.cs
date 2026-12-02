using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class SearchAssistScenario : ISampleScenario
{
    public string Name => "search.assist";

    public string Group => "Search";

    public string Description => "Ask the server for search query completions.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var result = await context.Api.PostSearchAssistAsync(
            new SearchSuggestions { Query = "pro", Caret = 3 },
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {result.Suggestions?.Count ?? 0} suggestion(s) for 'pro'");
    }
}