using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Search;

public sealed class AssistScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Ask the server for search query completions.";

    public override async Task RunAsync(SampleContext context)
    {
        var result = (await context.Api.PostSearchAssistAsync(
            new SearchSuggestionsRequest { Query = "pro", Caret = 3 },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {result.Suggestions?.Count ?? 0} suggestion(s) for 'pro'");
    }
}