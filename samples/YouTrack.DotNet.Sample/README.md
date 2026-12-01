# YouTrack.DotNet sample

A minimal console app that wires the standalone `YouTrack.DotNet` through dependency
injection, the way `Movies.Api.Sdk.Consumer` wires `IMoviesApi` in the course project.

```cmd
set "YOUTRACK_TOKEN=perm:your-token"
set "YOUTRACK_URL=https://youtrack.example.com"
dotnet run --project samples/YouTrack.DotNet.Sample
```

`YOUTRACK_URL` accepts a server root (`https://host`) or an API root
(`https://host/api`) and defaults to `YouTrackClient.DefaultBaseUrl`.

The app builds a `ServiceCollection`, calls `AddYouTrackApi(baseAddress, token)`,
resolves `IYouTrackApi` and prints the authenticated user plus the latest three issues.

```csharp
var services = new ServiceCollection();
services.AddYouTrackApi(new Uri("https://youtrack.example.com/api"), token);

await using var provider = services.BuildServiceProvider();
var api = provider.GetRequiredService<IYouTrackApi>();
```

`AddYouTrackApi` registers `IYouTrackApi` as a typed `HttpClient`; it sets the base
address and the `Authorization: Bearer` header, so callers only see the interface.