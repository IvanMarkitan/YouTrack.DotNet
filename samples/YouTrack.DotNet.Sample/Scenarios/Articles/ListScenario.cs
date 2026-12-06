namespace YouTrack.DotNet.Sample.Scenarios.Articles;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List knowledge base articles.";

    public override async Task RunAsync(SampleContext context)
    {
        var articles = (await context.Api.GetArticlesAsync(
            fields: "id,idReadable,summary",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {articles.Count} article(s)");
        foreach (var article in articles.Take(10))
        {
            context.WriteLine($"  {article.IdReadable}  {article.Summary}");
        }
    }
}