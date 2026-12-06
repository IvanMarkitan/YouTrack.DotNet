using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Tags;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the tags visible to the token.";

    public override async Task RunAsync(SampleContext context)
    {
        var tags = (await context.Api.GetTagsAsync(
            new GetTagsParameters { Fields = "id,name" },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {tags.Count} tag(s)");
        foreach (var tag in tags.Take(10))
        {
            context.WriteLine($"  {tag.Id}  {tag.Name}");
        }
    }
}