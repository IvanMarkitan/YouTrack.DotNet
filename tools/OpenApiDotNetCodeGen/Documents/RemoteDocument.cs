using System.Text;
using System.Text.Json.Nodes;
#if !NETSTANDARD2_0
using System.Net.Http;
#endif

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Reads the document a remote <c>$ref</c> names, so a reference into a published schema is imported
/// the way a reference into a file beside the document is: the bytes are parsed by
/// <see cref="SpecDocument"/> and registered under the component the reference names. A URL is
/// fetched once per run, because the run that imported it memoizes the document it answered.
/// </summary>
internal static class RemoteDocument
{
    /// <summary>
    /// The fetch a run hands to <see cref="SpecReferences.Resolve"/>, or <see langword="null"/> in
    /// the build the compiler loads, which reaches no network: there a remote reference stays
    /// external and lint reports it as it always has.
    /// </summary>
#if NETSTANDARD2_0
    public static Func<string, Result<JsonObject, DocumentFailure>>? Fetch => null;
#else
    public static Func<string, Result<JsonObject, DocumentFailure>>? Fetch => Read;
#endif

    /// <summary>
    /// The document at <paramref name="url"/>, or why it could not be read. A status outside 2xx, a
    /// host that answers nothing and a body that is neither JSON nor YAML are the one failure: the
    /// run reports the URL and what went wrong rather than generating from part of a document.
    /// </summary>
    public static Result<JsonObject, DocumentFailure> Read(string url)
    {
#if NETSTANDARD2_0
        return Unreadable(url, "this build reaches no network");
#else
        return Download(url);
#endif
    }

    private static Result<JsonObject, DocumentFailure> Unreadable(string url, string reason) =>
        Result<JsonObject, DocumentFailure>.Fail(new DocumentFailure.UnreadableDocument(url, reason));

#if !NETSTANDARD2_0
    private static readonly HttpClient Http = Client();

    private static HttpClient Client()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(CodeGenSettings.ToolName);
        return client;
    }

    /// <summary>Fetches and parses the document at <paramref name="url"/> in one GET.</summary>
    private static Result<JsonObject, DocumentFailure> Download(string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        try
        {
            using var response = Http.Send(request);
            if (!response.IsSuccessStatusCode)
            {
                return Unreadable(url, $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd());
            }

            return Parse(url, response);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException)
        {
            return Unreadable(url, exception.Message);
        }
    }

    /// <summary>
    /// The document the response body holds. JSON is UTF-8 by definition, so the bytes are decoded as
    /// UTF-8 and no other encoding is guessed from them, which is what the loader does to a file.
    /// </summary>
    private static Result<JsonObject, DocumentFailure> Parse(string url, HttpResponseMessage response)
    {
        using var body = response.Content.ReadAsStream();
        using var reader = new StreamReader(body, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return SpecDocument.TryParse(reader.ReadToEnd())
            .MapFailure<DocumentFailure>(failure => new DocumentFailure.UnreadableDocument(url, failure.Message));
    }
#endif
}