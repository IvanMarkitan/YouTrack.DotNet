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
        Handler = new StubHttpMessageHandler(Respond);
    }

    public StubHttpMessageHandler Handler { get; }

    public IReadOnlyList<RecordedRequest> Requests => Handler.Requests;

    public OfflineYouTrack Set(
        HttpMethod method,
        string path,
        Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _routes[$"{method.Method} {path}"] = responder;
        return this;
    }

    public static HttpResponseMessage Json(int status, string body) =>
        new((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    private HttpResponseMessage Respond(HttpRequestMessage request)
    {
        var key = $"{request.Method.Method} {request.RequestUri!.AbsolutePath}";
        return _routes.TryGetValue(key, out var responder)
            ? responder(request)
            : Json(404, $$"""{"error":"no fixture for {{key}}"}""");
    }
}