using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Search;

public sealed class AssistCommandScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Ask for completions of a command-style query.";

    public override async Task RunAsync(SampleContext context)
    {
        var result = (await context.Api.PostSearchAssistAsync(
            new SearchSuggestionsRequest { Query = "State ", Caret = 6 },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {result.Suggestions?.Count ?? 0} suggestion(s) for 'State '");
    }
}