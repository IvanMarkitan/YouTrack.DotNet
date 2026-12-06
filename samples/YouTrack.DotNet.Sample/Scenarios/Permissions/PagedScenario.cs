namespace YouTrack.DotNet.Sample.Scenarios.Permissions;

public sealed class PagedScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Walk the permission list with $skip and $top.";

    public override async Task RunAsync(SampleContext context)
    {
        const int pageSize = 20;

        for (var skip = 0; skip < 2 * pageSize; skip += pageSize)
        {
            var page = (await context.Api.GetPermissionsAsync(
                fields: "id,name",
                skip: skip,
                top: pageSize,
                cancellationToken: context.CancellationToken)).Data;

            context.WriteLine($"  page at skip={skip}: {page.Count} permission(s)");

            if (page.Count < pageSize)
            {
                break;
            }
        }
    }
}