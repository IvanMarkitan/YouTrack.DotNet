using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Tests;

public sealed class YouTrackClientTests
{
    private static (YouTrackClient Client, StubHttpMessageHandler Handler) CreateClient(
        HttpStatusCode statusCode,
        string payload,
        string baseAddress = "https://example.test/api/")
    {
        var handler = new StubHttpMessageHandler(statusCode, payload);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri(baseAddress) };
        return (new YouTrackClient(httpClient), handler);
    }

    [Fact]
    public async Task GetIssuesAsync_BuildsEscapedQueryAndDeserializesList()
    {
        var (client, handler) = CreateClient(
            HttpStatusCode.OK,
            """[{"$type":"Issue","id":"1-1","summary":"Hello"}]""");

        var issues = (await client.GetIssuesAsync(
            new GetIssuesParameters
            {
                Query = "project: DEMO",
                Fields = "$type,id,summary",
                Skip = 5,
                Top = 10,
            })).Data;

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://example.test/api/issues?query=project%3A%20DEMO&fields=%24type%2Cid%2Csummary&%24skip=5&%24top=10",
            request.Uri.AbsoluteUri);

        var issue = Assert.Single(issues);
        Assert.Equal("1-1", issue.Id);
        Assert.Equal("Hello", issue.Summary);
    }

    [Fact]
    public async Task GetUsersMeAsync_SendsSpecFieldsDefaultAndReturnsMe()
    {
        var (client, handler) = CreateClient(
            HttpStatusCode.OK,
            """{"$type":"Me","id":"2-1","login":"demo.user"}""");

        var me = (await client.GetUsersMeAsync()).Data;

        var request = Assert.Single(handler.Requests);
        Assert.Equal("/api/users/me", request.Uri.AbsolutePath);
        Assert.Contains("fields=%24type%2Cbanned%2Cemail%2CfullName%2Cguest%2Cid%2Clogin%2CringId", request.Uri.Query);

        Assert.IsType<Me>(me);
        Assert.Equal("2-1", me.Id);
        Assert.Equal("demo.user", me.Login);
    }

    [Fact]
    public async Task PostIssuesByIdAsync_EscapesPathAndOmitsNulls()
    {
        var (client, handler) = CreateClient(
            HttpStatusCode.OK,
            """{"$type":"Issue","id":"1-2"}""");

        var issue = (await client.PostIssuesByIdAsync(
            "DEMO 1/2",
            new IssueRequest { Project = new Project { Id = "0-0" }, Summary = "Created" },
            fields: "$type,id")).Data;

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/issues/DEMO%201%2F2", request.Uri.AbsolutePath);
        Assert.Equal("""{"project":{"id":"0-0"},"summary":"Created"}""", request.Body);
        Assert.Equal("application/json", request.MediaType);
        Assert.Equal("1-2", issue.Id);
    }

    [Fact]
    public async Task Activities_DeserializeLateDiscriminatorToDerivedType()
    {
        var (client, _) = CreateClient(
            HttpStatusCode.OK,
            """[{"id":"a-1","timestamp":123,"$type":"CreatedDeletedActivityItem"}]""");

        var activities = (await client.GetIssuesByIdActivitiesAsync(
            "DEMO-1",
            new GetIssuesByIdActivitiesParameters { Fields = "$type,id,timestamp" })).Data;

        var activity = Assert.Single(activities);
        Assert.IsType<CreatedDeletedActivityItem>(activity);
        Assert.Equal("a-1", activity.Id);
        Assert.Equal(123, activity.Timestamp);
    }

    [Fact]
    public async Task Activities_WithoutDiscriminator_FallBackToDeclaredType()
    {
        var (client, _) = CreateClient(
            HttpStatusCode.OK,
            """[{"id":"a-2","targetMember":"summary"}]""");

        var activities = (await client.GetIssuesByIdActivitiesAsync(
            "DEMO-1",
            new GetIssuesByIdActivitiesParameters { Fields = "$type,id,targetMember" })).Data;

        var activity = Assert.Single(activities);
        Assert.IsType<ActivityItem>(activity);
        Assert.Equal("a-2", activity.Id);
        Assert.Equal("summary", activity.TargetMember);
    }

    [Fact]
    public void EveryGeneratedUnionBuildsMetadataWithoutAConverter()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            AllowOutOfOrderMetadataProperties = true,
        };

        var unions = typeof(ActivityItem).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<JsonPolymorphicAttribute>(inherit: false) is not null)
            .ToList();

        Assert.NotEmpty(unions);
        foreach (var union in unions)
        {
            var info = options.GetTypeInfo(union);
            Assert.NotNull(info.PolymorphismOptions);
            Assert.NotEmpty(info.PolymorphismOptions.DerivedTypes);
        }
    }

    [Fact]
    public void Activities_DeserializeThroughPlainSystemTextJsonPolymorphism()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            AllowOutOfOrderMetadataProperties = true,
        };

        var activity = JsonSerializer.Deserialize<ActivityItem>(
            """{"$type":"CreatedDeletedActivityItem","id":"a-3"}""",
            options);

        Assert.IsType<CreatedDeletedActivityItem>(activity);
    }

    [Fact]
    public async Task FailedResponse_ReturnsAFailedEnvelopeWithAnApiError()
    {
        const string payload = """{"error":"Unauthorized","error_description":"Token is invalid"}""";
        var (client, _) = CreateClient(HttpStatusCode.Unauthorized, payload);

        var response = await client.GetUsersMeAsync();

        Assert.False(response.IsSuccess);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = Assert.IsType<ApiError>(response.Error);
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Equal("https://example.test/api/users/me?fields=%24type%2Cbanned%2Cemail%2CfullName%2Cguest%2Cid%2Clogin%2CringId", error.RequestUri?.AbsoluteUri);
        Assert.Equal(payload, error.Body);
        Assert.Equal("Unauthorized", error.Content?.GetProperty("error").GetString());
        Assert.Contains("YouTrack returned 401 (Unauthorized)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailedResponse_DataThrowsWithTheFailureMessage()
    {
        var (client, _) = CreateClient(HttpStatusCode.Unauthorized, """{"error":"Unauthorized"}""");

        var response = await client.GetUsersMeAsync();

        var exception = Assert.Throws<InvalidOperationException>(() => response.Data);
        Assert.Contains("401 (Unauthorized)", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailedDelete_ReturnsAFailedEnvelopeWithoutAJsonBody()
    {
        var (client, _) = CreateClient(HttpStatusCode.InternalServerError, string.Empty);

        var response = await client.DeleteIssuesByIdAsync("DEMO-1");

        Assert.False(response.IsSuccess);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Null(response.Error?.Content);
    }

    [Fact]
    public async Task EmptyPayload_ReturnsEmptyList()
    {
        var (client, handler) = CreateClient(HttpStatusCode.OK, string.Empty);

        var users = (await client.GetUsersAsync(fields: "id")).Data;

        Assert.Empty(users);
        Assert.Equal("https://example.test/api/users?fields=id", Assert.Single(handler.Requests).Uri.AbsoluteUri);
    }

    [Fact]
    public async Task DeleteIssuesByIdAsync_SendsDeleteWithoutBody()
    {
        var (client, handler) = CreateClient(HttpStatusCode.OK, string.Empty);

        await client.DeleteIssuesByIdAsync("DEMO-1");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("/api/issues/DEMO-1", request.Uri.AbsolutePath);
        Assert.Null(request.Body);
    }

    [Fact]
    public async Task Client_NormalizesBaseAddressWithoutTrailingSlash()
    {
        var (client, handler) = CreateClient(
            HttpStatusCode.OK,
            """{"$type":"Me","id":"2-1"}""",
            baseAddress: "https://example.test/api");

        await client.GetUsersMeAsync();

        Assert.StartsWith("/api/users/me", Assert.Single(handler.Requests).Uri.AbsolutePath);
    }

    [Fact]
    public async Task Client_ForwardsBearerTokenFromHttpClient()
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK, """{"$type":"Me","id":"2-1"}""");
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/api/") };
        httpClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "test-token");

        var client = new YouTrackClient(httpClient);
        await client.GetUsersMeAsync();

        Assert.Equal("Bearer test-token", Assert.Single(handler.Requests).Authorization);
    }

    [Fact]
    public async Task Client_UsesTheDefaultBaseUrlWhenTheWrappedClientHasNone()
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK, """{"$type":"Me","id":"2-1"}""");
        var client = new YouTrackClient(new HttpClient(handler));

        await client.GetUsersMeAsync();

        Assert.StartsWith(
            YouTrackClient.DefaultBaseUrl.AbsoluteUri,
            Assert.Single(handler.Requests).Uri.AbsoluteUri);
    }

    [Fact]
    public void Client_OwnsNothingToDispose()
    {
        Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(YouTrackClient)));
    }

    [Fact]
    public async Task Response_ReadsRetryAfterAsADelayOrAnInstantAndRefusesARepeatedOrBadValue()
    {
        var delayed = await ReadRetryAfterAsync("120");
        Assert.Equal(TimeSpan.FromMinutes(2), delayed.RetryAfter?.Delta);
        Assert.Null(delayed.RetryAfter?.Date);

        var dated = await ReadRetryAfterAsync("Wed, 21 Oct 2015 07:28:00 GMT");
        Assert.Null(dated.RetryAfter?.Delta);
        Assert.Equal(
            new DateTimeOffset(2015, 10, 21, 7, 28, 0, TimeSpan.Zero),
            dated.RetryAfter?.Date);

        Assert.Null((await ReadRetryAfterAsync()).RetryAfter);

        // A repeated header arrives joined with ", ", which is neither form, so no delay wins.
        Assert.Null((await ReadRetryAfterAsync("120", "60")).RetryAfter);
        Assert.Null((await ReadRetryAfterAsync("soon")).RetryAfter);
    }

    [Fact]
    public void Response_DisposesTheStreamBodyItOwnsAndLeavesAnotherBodyReadable()
    {
        var body = new MemoryStream([1, 2, 3]);
        var streamed = new ApiResponse<Stream>(body, HttpStatusCode.OK, new Dictionary<string, string>());

        // The body is readable until the envelope is disposed, since the envelope owns it.
        Assert.Equal(3, streamed.Data.Length);

        streamed.Dispose();

        Assert.False(body.CanRead);
        Assert.Throws<ObjectDisposedException>(() => body.ReadByte());

        // A body that belongs to the caller is left alone: disposing answers the same data after.
        using var text = new ApiResponse<string>("kept", HttpStatusCode.OK, new Dictionary<string, string>());
        text.Dispose();
        Assert.Equal("kept", text.Data);
    }

    private static async Task<ApiResponse<Me>> ReadRetryAfterAsync(params string[] retryAfter)
    {
        var handler = new StubHttpMessageHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent(string.Empty, Encoding.UTF8, "application/json"),
            };
            foreach (var value in retryAfter)
            {
                response.Headers.TryAddWithoutValidation("Retry-After", value);
            }

            return response;
        });
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/api/") };
        return await new YouTrackClient(httpClient).GetUsersMeAsync();
    }
}