using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace YouTrack.DotNet.Tests;

/// <summary>Guards the surface that mirrors the 6.SDK convention.</summary>
public sealed class SdkConventionTests
{
    [Fact]
    public void YouTrackClient_ImplementsTheApiInterface()
    {
        using var http = new HttpClient(new StubHttpMessageHandler(HttpStatusCode.OK, string.Empty))
        {
            BaseAddress = new Uri("https://example.test/api/"),
        };
        using var client = new YouTrackClient(http);

        Assert.IsAssignableFrom<IYouTrackApi>(client);
    }

    [Fact]
    public void ApiEndpoints_ExposeTheGeneratedRouteTemplates()
    {
        Assert.Equal("issues", ApiEndpoints.Issues.Base);
        Assert.Equal("issues/{id}", ApiEndpoints.Issues.ById);
        Assert.Equal("issues/{id}/attachments", ApiEndpoints.Issues.ByIdAttachments);
        Assert.Equal("users/me", ApiEndpoints.Users.Me);
    }

    [Fact]
    public async Task AddYouTrackApi_RegistersTheInterfaceWithBaseAddressAndBearerToken()
    {
        var handler = new StubHttpMessageHandler(
            HttpStatusCode.OK,
            """{"$type":"Me","id":"2-1","login":"demo.user"}""");

        var services = new ServiceCollection();
        services
            .AddYouTrackApi(new Uri("https://example.test/api"), "test-token")
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        await using var provider = services.BuildServiceProvider();
        var api = provider.GetRequiredService<IYouTrackApi>();

        var me = (await api.GetUsersMeAsync(fields: "$type,id,login")).Data;

        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://example.test/api/users/me?fields=%24type%2Cid%2Clogin",
            request.Uri.AbsoluteUri);
        Assert.Equal("Bearer test-token", request.Authorization);
        Assert.Equal("2-1", me.Id);
        Assert.Equal("demo.user", me.Login);
    }
}