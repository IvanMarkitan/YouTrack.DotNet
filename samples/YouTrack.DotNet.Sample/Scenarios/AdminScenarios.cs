namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class AdminProjectsScenario : ISampleScenario
{
    public string Name => "admin.projects";

    public string Group => "Admin";

    public string Description => "List the projects with an administration selector.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var projects = await context.Api.GetAdminProjectsAsync(
            fields: "id,shortName,name",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {projects.Count} project(s)");
        foreach (var project in projects.Take(10))
        {
            context.WriteLine($"  {project.ShortName,-10} {project.Name}");
        }
    }
}

public sealed class AdminCustomFieldsScenario : ISampleScenario
{
    public string Name => "admin.custom-fields";

    public string Group => "Admin";

    public string Description => "List the custom field definitions available to projects.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var fields = await context.Api.GetAdminCustomFieldSettingsCustomFieldsAsync(
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {fields.Count} custom field definition(s)");
        foreach (var field in fields.Take(5))
        {
            context.WriteLine($"  {field.Id}");
        }
    }
}

public sealed class AdminTelemetryScenario : ISampleScenario
{
    public string Name => "admin.telemetry";

    public string Group => "Admin";

    public string Description => "Read the installation telemetry summary.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var telemetry = await context.Api.GetAdminTelemetryAsync(
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  telemetry received ({telemetry.GetType().Name})");
    }
}