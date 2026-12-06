namespace YouTrack.DotNet.Sample.Scenarios.IssueLinkTypes;

public sealed class SingleScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one issue link type by its id.";

    public override async Task RunAsync(SampleContext context)
    {
        var types = (await context.Api.GetIssueLinkTypesAsync(
            fields: "id",
            top: 1,
            cancellationToken: context.CancellationToken)).Data;

        var first = types.FirstOrDefault()
            ?? throw new InvalidOperationException("This installation defines no issue link types.");

        var type = (await context.Api.GetIssueLinkTypesByIdAsync(
            first.Id!,
            fields: "id,name,sourceToTarget,targetToSource",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {type.Name}: {type.SourceToTarget} / {type.TargetToSource}");
    }
}