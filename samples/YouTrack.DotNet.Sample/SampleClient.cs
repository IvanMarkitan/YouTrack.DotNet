using Microsoft.Extensions.DependencyInjection;
using YouTrack.DotNet;

namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>
/// The composition root: registers the client the way a consumer would and keeps the container
/// alive beside the <see cref="IYouTrackApi"/> it resolves.
/// </summary>
public sealed class SampleClient : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    private SampleClient(ServiceProvider provider, IYouTrackApi api)
    {
        _provider = provider;
        Api = api;
    }

    public IYouTrackApi Api { get; }

    public static SampleClient Connect(SampleSettings settings)
    {
        var services = new ServiceCollection();
        services.AddYouTrackApi(settings.ApiRoot, settings.Token);

        var provider = services.BuildServiceProvider();
        return new SampleClient(provider, provider.GetRequiredService<IYouTrackApi>());
    }

    public ValueTask DisposeAsync() => _provider.DisposeAsync();
}