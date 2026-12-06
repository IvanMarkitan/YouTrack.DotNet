namespace YouTrack.DotNet.Sample.Scenarios.Admin;

public sealed class CustomFieldsScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the custom field definitions available to projects.";

    public override async Task RunAsync(SampleContext context)
    {
        var fields = (await context.Api.GetAdminCustomFieldSettingsCustomFieldsAsync(
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {fields.Count} custom field definition(s)");
        foreach (var field in fields.Take(5))
        {
            context.WriteLine($"  {field.Id}");
        }
    }
}