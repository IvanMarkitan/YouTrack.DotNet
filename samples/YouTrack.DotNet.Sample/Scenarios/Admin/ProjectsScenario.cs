namespace YouTrack.DotNet.Sample.Scenarios.Admin;

public sealed class ProjectsScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the projects with an administration selector.";

    public override async Task RunAsync(SampleContext context)
    {
        var projects = (await context.Api.GetAdminProjectsAsync(
            fields: "id,shortName,name",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {projects.Count} project(s)");
        foreach (var project in projects.Take(10))
        {
            context.WriteLine($"  {project.ShortName,-10} {project.Name}");
        }
    }
}