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
    /// <exception cref="ArgumentNullException">
    /// <paramref name="services"/>, <paramref name="baseAddress"/> or
    /// <paramref name="permanentToken"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="permanentToken"/> is empty or whitespace.
    /// </exception>
    /// <remarks>
    /// Registers <see cref="IYouTrackApi"/> with a typed <see cref="HttpClient"/> whose base address
    /// is set verbatim; the client normalizes it later and does not append <c>/api</c>. The token
    /// rides a <see cref="YouTrackBearerTokenHandler"/> attached to that client's pipeline
    /// rather than the client's default headers, so two registrations keep their own credential.
    /// The client resolves to a transient, so do not capture it in a singleton.
    /// </remarks>
    public static IHttpClientBuilder AddYouTrackApi(
        this IServiceCollection services,
        Uri baseAddress,
        string permanentToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

        services.AddTransient<YouTrackBearerTokenHandler>(
            _ => new YouTrackBearerTokenHandler(permanentToken));

        return services
            .AddHttpClient<IYouTrackApi, YouTrackClient>(client => client.BaseAddress = baseAddress)
            .AddHttpMessageHandler<YouTrackBearerTokenHandler>();
    }
}