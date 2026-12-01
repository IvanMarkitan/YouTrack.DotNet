using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YouTrack.DotNet;

/// <summary>
/// Hand-written HTTP plumbing for the generated YouTrack REST client. The typed
/// operations live in the <c>Generated</c> folder and extend this partial class.
/// </summary>
public sealed partial class YouTrackClient : IYouTrackApi, IDisposable
{
    /// <summary>The API root published by the OpenAPI document.</summary>
    public static readonly Uri DefaultBaseUrl = new("https://youtrack.example.com/api/");

    private static readonly JsonSerializerOptions SerializerOptions = YouTrackJson.Options;

    private readonly HttpClient _httpClient;
    private readonly bool _disposeHttpClient;
    private readonly Uri _baseUri;

    /// <summary>
    /// Wraps an existing <see cref="HttpClient"/>, using its base address when one
    /// is set and <see cref="DefaultBaseUrl"/> otherwise. The client is not disposed
    /// by this instance.
    /// </summary>
    public YouTrackClient(HttpClient httpClient)
        : this(httpClient, disposeHttpClient: false)
    {
    }

    /// <summary>
    /// Creates a client for a YouTrack installation that authenticates every request
    /// with a permanent token.
    /// </summary>
    public YouTrackClient(string baseUrl, string permanentToken)
        : this(new HttpClient(), disposeHttpClient: true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

        _baseUri = NormalizeBaseUri(new Uri(baseUrl, UriKind.Absolute));
        _httpClient.BaseAddress = _baseUri;
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", permanentToken);
    }

    private YouTrackClient(HttpClient httpClient, bool disposeHttpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        _httpClient = httpClient;
        _disposeHttpClient = disposeHttpClient;
        _baseUri = httpClient.BaseAddress is { } address ? NormalizeBaseUri(address) : DefaultBaseUrl;
    }

    private static Uri NormalizeBaseUri(Uri uri) =>
        uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");

    private Uri BuildUri(string relativePath, List<KeyValuePair<string, string?>>? query = null)
    {
        var builder = new StringBuilder(relativePath);
        if (query is { Count: > 0 })
        {
            builder.Append('?');
            for (var index = 0; index < query.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append('&');
                }

                builder.Append(Uri.EscapeDataString(query[index].Key));
                builder.Append('=');
                builder.Append(Uri.EscapeDataString(query[index].Value ?? string.Empty));
            }
        }

        return new Uri(_baseUri, builder.ToString());
    }

    /// <summary>
    /// Fills the <c>{name}</c> placeholders of an <see cref="ApiEndpoints"/> template with
    /// already-escaped path values, in the order the placeholders appear.
    /// </summary>
    private static string BuildPath(string template, params string[] values)
    {
        var builder = new StringBuilder(template.Length);
        var value = 0;

        for (var index = 0; index < template.Length; index++)
        {
            if (template[index] != '{')
            {
                builder.Append(template[index]);
                continue;
            }

            var end = template.IndexOf('}', index + 1);
            if (end < 0 || value >= values.Length)
            {
                throw new FormatException($"Route template '{template}' has an unmatched or unbound placeholder.");
            }

            builder.Append(values[value++]);
            index = end;
        }

        return builder.ToString();
    }

    private static HttpContent JsonBody<T>(T body) =>
        new StringContent(JsonSerializer.Serialize(body, SerializerOptions), Encoding.UTF8, "application/json");

    private async Task<T?> SendAsync<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var payload = await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(payload) ? default : JsonSerializer.Deserialize<T>(payload, SerializerOptions);
    }

    private async Task SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        _ = await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);

    private async Task<string> ExecuteAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new YouTrackApiException(response.StatusCode, request.RequestUri, payload);
        }

        return payload;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposeHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}