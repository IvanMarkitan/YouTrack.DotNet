using Microsoft.Extensions.DependencyInjection;

namespace Library.Sdk;

/// <summary>Registers the Library client with dependency injection.</summary>
public static class LibraryServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ILibraryApi"/> as a typed <see cref="HttpClient"/> that targets
    /// <paramref name="baseAddress"/> and sends <paramref name="permanentToken"/> as a bearer token.
    /// </summary>
    /// <param name="services">The service collection to add the client to.</param>
    /// <param name="baseAddress">The API root, for example <c>https://host/api</c>.</param>
    /// <param name="permanentToken">A Library permanent token.</param>
    /// <returns>The builder, so the primary handler of the client can be configured further.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="services"/>, <paramref name="baseAddress"/> or
    /// <paramref name="permanentToken"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="permanentToken"/> is empty or whitespace.
    /// </exception>
    /// <remarks>
    /// Registers <see cref="ILibraryApi"/> with a typed <see cref="HttpClient"/> whose base address
    /// is set verbatim; the client normalizes it later and does not append <c>/api</c>. The token
    /// rides a <see cref="LibraryBearerTokenHandler"/> attached to that client's pipeline
    /// rather than the client's default headers, and the handler is built for this registration
    /// alone instead of being put in the container, so no other registration can replace the
    /// credential this one was given.
    /// The client resolves to a transient, so do not capture it in a singleton.
    /// </remarks>
    public static IHttpClientBuilder AddLibraryApi(
        this IServiceCollection services,
        Uri baseAddress,
        string permanentToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

        return services
            .AddHttpClient<ILibraryApi, LibraryClient>(client => client.BaseAddress = baseAddress)
            .AddHttpMessageHandler(() => new LibraryBearerTokenHandler(permanentToken));
    }
}