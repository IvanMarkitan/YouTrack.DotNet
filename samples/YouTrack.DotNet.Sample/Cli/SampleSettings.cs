using System.Diagnostics.CodeAnalysis;
using YouTrack.DotNet;

namespace YouTrack.DotNet.Sample.Cli;

/// <summary>Where to connect and as whom, read from the environment or the command line.</summary>
public sealed class SampleSettings
{
    private const string DefaultProject = "DEMO";

    public SampleSettings(Uri apiRoot, string token, string projectShortName)
    {
        ApiRoot = apiRoot;
        Token = token;
        ProjectShortName = projectShortName;
    }

    /// <summary>The API root, always absolute and ending with a slash.</summary>
    public Uri ApiRoot { get; }

    public string Token { get; }

    public string ProjectShortName { get; }

    /// <summary>
    /// Reads <c>YOUTRACK_TOKEN</c>, <c>YOUTRACK_URL</c> and <c>YOUTRACK_PROJECT</c>, or returns
    /// the message that explains what is missing. A <paramref name="project"/> named on the command
    /// line wins over <c>YOUTRACK_PROJECT</c>, which in turn wins over <c>DEMO</c>.
    /// </summary>
    /// <param name="project">The scratch project from the command line, or <see langword="null"/>.</param>
    public static bool TryRead(
        string? project,
        [NotNullWhen(true)] out SampleSettings? settings,
        [NotNullWhen(false)] out string? problem)
    {
        var token = Environment.GetEnvironmentVariable("YOUTRACK_TOKEN")?.Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            settings = null;
            problem = $"""
                YOUTRACK_TOKEN is not set.
                Create a permanent token in YouTrack (Profile -> Account Security -> New token) and
                expose it to this process. Optionally set YOUTRACK_URL (default:
                  {YouTrackClient.DefaultBaseUrl}).
                """;
            return false;
        }

        var configured = project?.Trim();
        if (string.IsNullOrWhiteSpace(configured))
        {
            configured = Environment.GetEnvironmentVariable("YOUTRACK_PROJECT")?.Trim();
        }

        settings = new SampleSettings(
            NormalizeApiRoot(Environment.GetEnvironmentVariable("YOUTRACK_URL")),
            token,
            string.IsNullOrWhiteSpace(configured) ? DefaultProject : configured);
        problem = null;
        return true;
    }

    /// <summary>
    /// Accepts a server root (<c>https://host</c>) or an API root (<c>https://host/api</c>) and
    /// returns the API root with the trailing slash that <see cref="HttpClient.BaseAddress"/> needs.
    /// </summary>
    public static Uri NormalizeApiRoot(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return YouTrackClient.DefaultBaseUrl;
        }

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
}