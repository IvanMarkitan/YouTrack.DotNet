using Microsoft.Extensions.DependencyInjection;
using YouTrack.DotNet;
using YouTrack.DotNet.Sample.Scenarios;

SampleOptions options;
try
{
    options = SampleOptions.Parse(args);
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}

if (options.ShowHelp)
{
    SampleOptions.PrintUsage();
    return 0;
}

if (options.ListOnly || (!options.HasSelection && !options.ReadOnly))
{
    PrintCatalog(ScenarioCatalog.All);
    return 0;
}

var selected = options.Select(ScenarioCatalog.All);
if (selected.Count == 0)
{
    Console.Error.WriteLine("No scenario matched the selection.");
    SampleOptions.PrintUsage();
    return 2;
}

var token = Environment.GetEnvironmentVariable("YOUTRACK_TOKEN")?.Trim();
if (string.IsNullOrWhiteSpace(token))
{
    Console.Error.WriteLine("YOUTRACK_TOKEN is not set.");
    Console.Error.WriteLine("Create a permanent token in YouTrack (Profile -> Account Security -> New token)");
    Console.Error.WriteLine("and expose it to this process. Optionally set YOUTRACK_URL (default:");
    Console.Error.WriteLine($"  {YouTrackClient.DefaultBaseUrl}).");
    return 2;
}

var baseAddress = ApiRoot(
    Environment.GetEnvironmentVariable("YOUTRACK_URL")?.Trim() ?? YouTrackClient.DefaultBaseUrl.ToString());

var project = Environment.GetEnvironmentVariable("YOUTRACK_PROJECT")?.Trim();
if (string.IsNullOrWhiteSpace(project))
{
    project = "DEMO";
}

var services = new ServiceCollection();
services.AddYouTrackApi(baseAddress, token);

await using var provider = services.BuildServiceProvider();
var api = provider.GetRequiredService<IYouTrackApi>();

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

var context = new SampleContext(api, Console.Out, project, cancellation.Token);
var failures = 0;

foreach (var scenario in selected)
{
    Console.WriteLine($"> {scenario.Name}  ({scenario.Group}, {(scenario.IsMutating ? "writes" : "reads")})");
    Console.WriteLine($"  {scenario.Description}");

    try
    {
        await scenario.RunAsync(context);
        Console.WriteLine("  done");
    }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine("  cancelled");
        failures++;
        break;
    }
    catch (YouTrackApiException exception)
    {
        Console.Error.WriteLine($"  failed: {(int)exception.StatusCode} {exception.StatusCode} - {exception.ResponseBody}");
        failures++;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"  failed: {exception.GetType().Name}: {exception.Message}");
        failures++;
    }

    Console.WriteLine();
}

Console.WriteLine($"{selected.Count - failures} of {selected.Count} scenario(s) succeeded.");
return failures == 0 ? 0 : 1;

static void PrintCatalog(IReadOnlyList<ISampleScenario> scenarios)
{
    Console.WriteLine("YouTrack.DotNet sample scenarios");
    Console.WriteLine();

    var width = scenarios.Max(scenario => scenario.Name.Length);
    foreach (var scenario in scenarios)
    {
        var mode = scenario.IsMutating ? "write" : "read ";
        Console.WriteLine($"  {scenario.Name.PadRight(width)}  {mode}  {scenario.Description}");
    }

    Console.WriteLine();
    Console.WriteLine($"  {scenarios.Count} scenario(s) across {scenarios.Select(s => s.Group).Distinct().Count()} group(s).");
    Console.WriteLine();
    Console.WriteLine("  dotnet run --project samples/YouTrack.DotNet.Sample -- --all");
    Console.WriteLine("  dotnet run --project samples/YouTrack.DotNet.Sample -- --group Issues");
    Console.WriteLine("  dotnet run --project samples/YouTrack.DotNet.Sample -- --scenario issues.search");
    Console.WriteLine("  dotnet run --project samples/YouTrack.DotNet.Sample -- --read-only");
}

// Accepts a server root (https://host) or an API root (https://host/api).
static Uri ApiRoot(string configured)
{
    var value = configured.Trim();
    if (!value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
        !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
    {
        value = "https://" + value;
    }

    value = value.TrimEnd('/');
    var path = new Uri(value).AbsolutePath.TrimEnd('/');
    return new Uri(path.EndsWith("/api", StringComparison.OrdinalIgnoreCase) ? value + "/" : value + "/api/");
}