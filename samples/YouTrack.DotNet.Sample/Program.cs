using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using YouTrack.DotNet;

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
    Environment.GetEnvironmentVariable("YOUTRACK_URL",EnvironmentVariableTarget.User) ?? YouTrackClient.DefaultBaseUrl.ToString());

var services = new ServiceCollection();
services.AddYouTrackApi(baseAddress, token);

await using var provider = services.BuildServiceProvider();
var api = provider.GetRequiredService<IYouTrackApi>();

try
{
    var me = await api.GetUsersMeAsync(fields: "id,login,fullName,email");
    Console.WriteLine("Authenticated user");
    Console.WriteLine(JsonSerializer.Serialize(me, JsonOptions));

    var issues = await api.GetIssuesAsync(
        top: 3,
        fields: "id,idReadable,summary,project(id,shortName)");

    Console.WriteLine();
    Console.WriteLine($"Latest {issues.Count} issue(s)");
    foreach (var issue in issues)
    {
        Console.WriteLine($"{issue.IdReadable}  {issue.Summary}  [{issue.Project?.ShortName}]");
    }
}
catch (YouTrackApiException exception)
{
    Console.Error.WriteLine($"YouTrack returned {(int)exception.StatusCode}: {exception.ResponseBody}");
    return 1;
}

return 0;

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

partial class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
}
