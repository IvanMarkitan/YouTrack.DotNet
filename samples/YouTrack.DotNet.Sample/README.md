# YouTrack.DotNet sample

A console app that exercises the published `YouTrack.DotNet` package through dependency
injection: 61 use cases across the 18 resource groups of the API.

```cmd
set "YOUTRACK_TOKEN=perm:your-token"
set "YOUTRACK_URL=https://youtrack.example.com"
set "YOUTRACK_PROJECT=DEMO"

dotnet run --project samples/YouTrack.DotNet.Sample -- --list
dotnet run --project samples/YouTrack.DotNet.Sample -- --scenario issues.search
dotnet run --project samples/YouTrack.DotNet.Sample -- --group Issues
dotnet run --project samples/YouTrack.DotNet.Sample -- --all
```

`YOUTRACK_URL` accepts a server root (`https://host`) or an API root
(`https://host/api`) and defaults to `YouTrackClient.DefaultBaseUrl`.
`YOUTRACK_PROJECT` is the short name of the scratch project the scenarios read and
write, and `--read-only` skips every scenario that mutates data. Scenarios that write
create a probe issue or tag, use it, and delete it in a `finally` block.

The app builds a `ServiceCollection` in `SampleClient.Connect`, calls
`AddYouTrackApi(baseAddress, token)` and resolves `IYouTrackApi`, so every scenario sees only
the interface:

```csharp
var services = new ServiceCollection();
services.AddYouTrackApi(new Uri("https://youtrack.example.com/api"), token);

await using var provider = services.BuildServiceProvider();
var api = provider.GetRequiredService<IYouTrackApi>();
```

The same scenarios run offline in CI against a stubbed `HttpMessageHandler`:

```cmd
dotnet test YouTrack.DotNet.slnx
```

See the Samples page of the documentation site for the full scenario table and the
design of `ISampleScenario`.