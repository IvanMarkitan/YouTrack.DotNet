using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.IssueLinkTypes;

public sealed class CreateScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Create an issue link type and delete it again.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var name = $"sample-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";

        var type = (await context.Api.PostIssueLinkTypesAsync(
            new IssueLinkTypeRequest
            {
                Name = name,
                SourceToTarget = "is tested by",
                TargetToSource = "tests",
            },
            fields: "$type,id,name,sourceToTarget,targetToSource",
            cancellationToken: context.CancellationToken)).Data;

        try
        {
            context.WriteLine($"  created '{type.Name}' ({type.Id})");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssueLinkTypesByIdAsync(type.Id!, cancellationToken: context.CancellationToken));
            context.WriteLine("  link type deleted");
        }
    }
}