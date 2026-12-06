namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class CustomFieldsScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the custom fields of one issue without re-reading the issue.";

    public override async Task RunAsync(SampleContext context)
    {
        var issueId = await context.AnyIssueIdAsync();

        var fields = (await context.Api.GetIssuesByIdCustomFieldsAsync(
            issueId,
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {fields.Count} custom field(s) on issue {issueId}");
        foreach (var field in fields.Take(5))
        {
            context.WriteLine($"  {field.Id}");
        }
    }
}