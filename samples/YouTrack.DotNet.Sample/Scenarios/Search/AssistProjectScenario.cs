using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Search;

public sealed class AssistProjectScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Ask for completions of a project-scoped search query.";

    public override async Task RunAsync(SampleContext context)
    {
        var query = $"project: {context.ProjectShortName}";

        var result = (await context.Api.PostSearchAssistAsync(
            new SearchSuggestionsRequest { Query = query, Caret = query.Length },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {result.Suggestions?.Count ?? 0} suggestion(s) for '{query}'");
    }
}