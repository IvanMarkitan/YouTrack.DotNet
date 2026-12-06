namespace YouTrack.DotNet.Sample.Scenarios.Articles;

public sealed class ReadScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Open the first article and print its summary.";

    public override async Task RunAsync(SampleContext context)
    {
        var articles = (await context.Api.GetArticlesAsync(
            fields: "id",
            top: 1,
            cancellationToken: context.CancellationToken)).Data;

        var article = articles.FirstOrDefault();
        if (article is null)
        {
            context.WriteLine("  no articles to read");
            return;
        }

        var full = (await context.Api.GetArticlesByIdAsync(
            article.Id!,
            fields: "id,idReadable,summary,content",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {full.IdReadable}  {full.Summary}");
        context.WriteLine($"  content length: {full.Content?.Length ?? 0}");
    }
}