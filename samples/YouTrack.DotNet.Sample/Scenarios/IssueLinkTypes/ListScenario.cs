namespace YouTrack.DotNet.Sample.Scenarios.IssueLinkTypes;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the link types an issue can use, in both directions.";

    public override async Task RunAsync(SampleContext context)
    {
        var types = (await context.Api.GetIssueLinkTypesAsync(
            fields: "id,name,sourceToTarget,targetToSource",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {types.Count} link type(s)");
        foreach (var type in types.Take(10))
        {
            context.WriteLine($"  {type.Name}: {type.SourceToTarget} / {type.TargetToSource}");
        }
    }
}