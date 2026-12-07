using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class LinkScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Link two probe issues with the first issue link type the server defines.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var source = await context.CreateProbeIssueAsync("Link source for the sample");

        try
        {
            var target = await context.CreateProbeIssueAsync("Link target for the sample");

            try
            {
                var types = (await context.Api.GetIssueLinkTypesAsync(
                    fields: "id,name",
                    cancellationToken: context.CancellationToken)).Data;

                var type = types.FirstOrDefault(candidate => candidate.Id is not null)
                    ?? throw new InvalidOperationException("This installation defines no issue link types.");

                await context.Api.PostIssuesByIdLinksByIssueLinkIdIssuesAsync(
                    source.Id!,
                    type.Id!,
                    new IssueRequest { Id = target.Id },
                    fields: "$type,id,idReadable",
                    cancellationToken: context.CancellationToken);

                var links = (await context.Api.GetIssuesByIdLinksAsync(
                    source.Id!,
                    fields: "id,direction",
                    cancellationToken: context.CancellationToken)).Data;

                context.WriteLine(
                    $"  linked {source.IdReadable} to {target.IdReadable} with '{type.Name}'; {links.Count} link(s) on the source");
            }
            finally
            {
                await context.DeleteIfPresentAsync(
                    () => context.Api.DeleteIssuesByIdAsync(target.Id!, cancellationToken: context.CancellationToken));
            }
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(source.Id!, cancellationToken: context.CancellationToken));
        }
    }
}