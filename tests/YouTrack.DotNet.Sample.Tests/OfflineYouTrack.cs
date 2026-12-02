using System.Net;
using System.Text;

namespace YouTrack.DotNet.Sample.Tests;

/// <summary>
/// Captures the outgoing request and hands it to a responder, so a scenario can run
/// without a YouTrack server.
/// </summary>
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    public List<RecordedRequest> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);

        Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, body));

        return _responder(request);
    }
}

internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Body);

/// <summary>
/// A route table keyed by method and path. Query strings are ignored, so one route
/// answers every selector a scenario uses for the same resource.
/// </summary>
internal sealed class OfflineYouTrack
{
    private readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> _routes =
        new(StringComparer.Ordinal);

    public OfflineYouTrack()
    {
        Handler = new StubHttpMessageHandler(request =>
        {
            var key = $"{request.Method.Method} {request.RequestUri!.AbsolutePath}";
            return _routes.TryGetValue(key, out var responder)
                ? responder(request)
                : Json(HttpStatusCode.NotFound, $$"""{"error":"no fixture for {{key}}"}""");
        });
    }

    public StubHttpMessageHandler Handler { get; }

    public IReadOnlyList<RecordedRequest> Requests => Handler.Requests;

    public OfflineYouTrack On(HttpMethod method, string path, string json) =>
        Set(method, path, _ => Json(HttpStatusCode.OK, json));

    public OfflineYouTrack On(HttpMethod method, string path, Func<HttpRequestMessage, string> json) =>
        Set(method, path, request => Json(HttpStatusCode.OK, json(request)));

    public OfflineYouTrack Empty(HttpMethod method, string path) =>
        Set(method, path, _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(string.Empty, Encoding.UTF8, "application/json"),
        });

    private OfflineYouTrack Set(
        HttpMethod method,
        string path,
        Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _routes[$"{method.Method} {path}"] = responder;
        return this;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}