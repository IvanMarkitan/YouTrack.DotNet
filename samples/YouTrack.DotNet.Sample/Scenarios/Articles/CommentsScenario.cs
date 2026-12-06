namespace YouTrack.DotNet.Sample.Scenarios.Articles;

public sealed class CommentsScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read the comment thread of the first article.";

    public override async Task RunAsync(SampleContext context)
    {
        var articles = (await context.Api.GetArticlesAsync(
            fields: "id",
            top: 1,
            cancellationToken: context.CancellationToken)).Data;

        var article = articles.FirstOrDefault();
        if (article is null)
        {
            context.WriteLine("  no articles to comment on");
            return;
        }

        var comments = (await context.Api.GetArticlesByIdCommentsAsync(
            article.Id!,
            fields: "id,text,created,author(login)",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {comments.Count} comment(s) on {article.Id}");
        foreach (var comment in comments.Take(5))
        {
            context.WriteLine($"  {comment.Author?.Login}: {comment.Text}");
        }
    }
}