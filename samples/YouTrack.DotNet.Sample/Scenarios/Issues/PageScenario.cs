using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class PageScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Walk a result set with $skip and $top until a short page arrives.";

    public override async Task RunAsync(SampleContext context)
    {
        const int pageSize = 20;
        var seen = 0;

        for (var skip = 0; ; skip += pageSize)
        {
            var page = (await context.Api.GetIssuesAsync(
                new GetIssuesParameters
                {
                    Query = $"project: {context.ProjectShortName}",
                    Fields = "id,idReadable",
                    Skip = skip,
                    Top = pageSize,
                },
                cancellationToken: context.CancellationToken)).Data;

            seen += page.Count;
            context.WriteLine($"  page at skip={skip}: {page.Count} issue(s)");

            if (page.Count < pageSize)
            {
                break;
            }
        }

        context.WriteLine($"  {seen} issue(s) in total");
    }
}