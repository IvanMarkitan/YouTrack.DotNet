namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class ListArticlesScenario : ISampleScenario
{
    public string Name => "articles.list";

    public string Group => "Knowledge base articles";

    public string Description => "List knowledge base articles.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var articles = await context.Api.GetArticlesAsync(
            fields: "id,idReadable,summary",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {articles.Count} article(s)");
        foreach (var article in articles.Take(10))
        {
            context.WriteLine($"  {article.IdReadable}  {article.Summary}");
        }
    }
}

public sealed class ReadArticleScenario : ISampleScenario
{
    public string Name => "articles.read";

    public string Group => "Knowledge base articles";

    public string Description => "Open the first article and print its summary.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var articles = await context.Api.GetArticlesAsync(
            fields: "id",
            top: 1,
            cancellationToken: context.CancellationToken);

        var article = articles.FirstOrDefault();
        if (article is null)
        {
            context.WriteLine("  no articles to read");
            return;
        }

        var full = await context.Api.GetArticlesByIdAsync(
            article.Id!,
            fields: "id,idReadable,summary,content",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {full.IdReadable}  {full.Summary}");
        context.WriteLine($"  content length: {full.Content?.Length ?? 0}");
    }
}

public sealed class ArticleCommentsScenario : ISampleScenario
{
    public string Name => "articles.comments";

    public string Group => "Knowledge base articles";

    public string Description => "Read the comment thread of the first article.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var articles = await context.Api.GetArticlesAsync(
            fields: "id",
            top: 1,
            cancellationToken: context.CancellationToken);

        var article = articles.FirstOrDefault();
        if (article is null)
        {
            context.WriteLine("  no articles to comment on");
            return;
        }

        var comments = await context.Api.GetArticlesByIdCommentsAsync(
            article.Id!,
            fields: "id,text,created,author(login)",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {comments.Count} comment(s) on {article.Id}");
        foreach (var comment in comments.Take(5))
        {
            context.WriteLine($"  {comment.Author?.Login}: {comment.Text}");
        }
    }
}