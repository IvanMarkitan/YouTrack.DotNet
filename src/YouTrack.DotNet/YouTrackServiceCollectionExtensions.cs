using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;

namespace YouTrack.DotNet;

/// <summary>Registers the YouTrack client with dependency injection.</summary>
public static class YouTrackServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IYouTrackApi"/> as a typed <see cref="HttpClient"/> that targets
    /// <paramref name="baseAddress"/> and sends <paramref name="permanentToken"/> as a bearer token.
    /// </summary>
    /// <param name="services">The service collection to add the client to.</param>
    /// <param name="baseAddress">The API root, for example <c>https://host/api</c>.</param>
    /// <param name="permanentToken">A YouTrack permanent token.</param>
    /// <returns>The builder, so the primary handler of the client can be configured further.</returns>
    public static IHttpClientBuilder AddYouTrackApi(
        this IServiceCollection services,
        Uri baseAddress,
        string permanentToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

        return services.AddHttpClient<IYouTrackApi, YouTrackClient>(client =>
        {
            client.BaseAddress = baseAddress;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", permanentToken);
        });
    }
}