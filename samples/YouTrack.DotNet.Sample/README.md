# YouTrack.DotNet sample

A console app that runs **61 use cases across the 18 resource groups** of the API. Each scenario is a
complete interaction — not a signature stub — and prints what it asked for and what came back.

The project compiles against the `YouTrack.DotNet` project under `src/` rather than a published
package, so a local client change is exercised without a release. Pass `-p:UsePackageReference=true`
to `dotnet build` or `dotnet test` to consume `YouTrack.DotNet` 0.1.6 from NuGet instead; that
version predates the `ApiResponse` envelope the scenarios call, so the package path compiles again
once a newer version is published.

## Run it

Set a token for a scratch project, then pick the scenarios:

```cmd
set "YOUTRACK_TOKEN=perm:your-token"
set "YOUTRACK_URL=https://youtrack.example.com"
set "YOUTRACK_PROJECT=DEMO"

dotnet run --project samples/YouTrack.DotNet.Sample -- --list
dotnet run --project samples/YouTrack.DotNet.Sample -- --scenario issues.search
dotnet run --project samples/YouTrack.DotNet.Sample -- --group Issues
dotnet run --project samples/YouTrack.DotNet.Sample -- --all
```

| Option | What it does |
| --- | --- |
| `--list` | Print every selector with its mode and description |
| `--scenario <name>` | Run one selector, for example `issues.search` |
| `--project <name>` | Scratch project for this run; overrides `YOUTRACK_PROJECT` |
| `--group <name>` | Run one resource group, for example `Issues` |
| `--all` | Run everything selected |
| `--read-only` | Skip the nine scenarios that create or change data |
| `--help` | Print the usage and the example commands |

| Variable | Meaning |
| --- | --- |
| `YOUTRACK_TOKEN` | Permanent token; required to reach the server |
| `YOUTRACK_URL` | Server root (`https://host`) or API root (`https://host/api`); defaults to `YouTrackClient.DefaultBaseUrl` |
| `YOUTRACK_PROJECT` | Short name of the scratch project; defaults to `DEMO`, and `--project` wins over it |
| `YOUTRACK_COMMAND` | Command text used by `issues.command`; defaults to `State Fixed` |

**With no arguments** the app runs the selection written in `Program.cs`, so a scenario can be
started straight from the IDE. Any argument hands the decision back to the command line.

## From code

`SampleApplication` is the entry the command line uses, and it takes a selection built in code just
as well:

```csharp
var application = new SampleApplication(Console.Out, Console.Error);

var exitCode = await application.RunAsync(SampleOptions.For("issues.search"));
```

`SampleOptions.For` takes one selector, `ForGroup` a resource group and `Every` the whole catalog;
each accepts `readOnly: true`, and `WithProject` names the scratch project as `--project` would:

```csharp
await application.RunAsync(SampleOptions.ForGroup("Issues", readOnly: true).WithProject("DEMO"));
```

Pass a `SampleSettings` as the second argument to skip the environment — it takes the API root, so
run a server root through `SampleSettings.NormalizeApiRoot` first:

```csharp
await application.RunAsync(
    SampleOptions.ForGroup("Users", readOnly: true),
    new SampleSettings(SampleSettings.NormalizeApiRoot("https://youtrack.example.com"), token, "DEMO"));
```

The exit code is `0` when the help, the catalog or every selected scenario succeeded, `1` when at
least one scenario failed, and `2` when the arguments or the environment cannot be acted on.

## What a run does

Every writing scenario creates a probe issue (or tag, saved query or link type), uses it, and deletes
it again in a `finally` block, so an exception still cleans up. Point `--project` or `YOUTRACK_PROJECT`
at a project you can afford to leave a deleted issue in, and keep the token out of shell history.

A failing scenario does not stop the run: it is printed with the server's status and body, counted,
and the rest of the selection still runs. The last line reports `n of m scenario(s) succeeded`.

Two scenarios depend on the installation rather than the client — `articles.*` needs the knowledge
base and `issues.work-item` needs time tracking — and fail with the server's own message when the
feature is missing.

## Inside the project

| Path | Contents |
| --- | --- |
| `Program.cs` | Hands the arguments to `SampleApplication`, or runs the code selection when there are none |
| `Cli/SampleApplication.cs` | The flow: parse, help or catalog, settings, run, exit code |
| `Cli/SampleClient.cs` | The composition root: `AddYouTrackApi` and the container beside the client |
| `Cli/SampleExitCode.cs` | The three codes a run returns: success, failed and usage |
| `Cli/SampleOptions.cs` | The parser, `SampleMode`, the `For`/`ForGroup`/`Every` factories and `WithProject` |
| `Cli/SampleSettings.cs` | The token, URL and project resolution, and the server-root/API-root rule |
| `Cli/ScenarioListing.cs` | The `--list` table |
| `Cli/ScenarioRunner.cs` | Runs the selection and turns each failure into a counted outcome |
| `Scenarios/ISampleScenario.cs` | The contract every use case implements |
| `Scenarios/ScenarioBase.cs` | Derives the selector and the group from the folder constants |
| `Scenarios/ScenarioCatalog.cs` | Concatenates the folder lists in display order |
| `Scenarios/SampleContext.cs` | Scratch project and probe helpers |
| `Scenarios/` | One folder per resource group, one file per scenario, 61 in all |

`SampleClient.Connect` is where dependency injection happens, so every scenario sees only
`IYouTrackApi`:

```csharp
var services = new ServiceCollection();
services.AddYouTrackApi(settings.ApiRoot, settings.Token);

await using var provider = services.BuildServiceProvider();
var api = provider.GetRequiredService<IYouTrackApi>();
```

Adding a use case means adding a file to the group's folder and one line to that folder's
`ScenarioGroup.Scenarios` list; `ScenarioBase` derives the selector from the folder prefix and the
class name.

## Offline tests

The scenarios also run with no server: `tests/YouTrack.DotNet.Sample.Tests` drives each one through
`YouTrackClient` against a stubbed `HttpMessageHandler`, reading canned JSON from
`Fixtures/<prefix>/<slug>.json` — `issues.search` is `Fixtures/issues/search.json`.

```cmd
dotnet test YouTrack.DotNet.slnx
```

The fixture tree mirrors the catalog by selector, and a test fails when the two disagree, so a rename
cannot leave a stale fixture behind. These runs need no token and none of the variables above.

The Samples page of the documentation site carries the full scenario table, the calls behind each
case and the design of `ISampleScenario`:
<https://ivanmarkitan.github.io/YouTrack.DotNet/Samples/>.
