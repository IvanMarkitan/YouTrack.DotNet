namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class IssueLinkTypesScenario : ISampleScenario
{
    public string Name => "issue-link-types.list";

    public string Group => "Issue link types";

    public string Description => "List the link types an issue can use, in both directions.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var types = await context.Api.GetIssueLinkTypesAsync(
            fields: "id,name,sourceToTarget,targetToSource",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {types.Count} link type(s)");
        foreach (var type in types.Take(10))
        {
            context.WriteLine($"  {type.Name}: {type.SourceToTarget} / {type.TargetToSource}");
        }
    }
}