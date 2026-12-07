using System.Net;
using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>
/// The client plus the scratch-project state a scenario needs. The project id and the
/// issue id are resolved once and cached, so a scenario that only reads costs one call.
/// </summary>
public sealed class SampleContext
{
    private string? _projectId;
    private string? _issueId;

    public SampleContext(
        IYouTrackApi api,
        TextWriter output,
        string projectShortName,
        CancellationToken cancellationToken,
        string? projectId = null,
        string? issueId = null)
    {
        Api = api;
        Output = output;
        ProjectShortName = projectShortName;
        CancellationToken = cancellationToken;
        _projectId = projectId;
        _issueId = issueId;
    }

    public IYouTrackApi Api { get; }

    public TextWriter Output { get; }

    public string ProjectShortName { get; }

    public CancellationToken CancellationToken { get; }

    public void WriteLine(string message) => Output.WriteLine(message);

    /// <summary>
    /// The database id of the scratch project. Administration read access gives the exact
    /// project; without it the id is taken from an issue in the project.
    /// </summary>
    public async Task<string> ProjectIdAsync()
    {
        if (_projectId is not null)
        {
            return _projectId;
        }

        var projectsResponse = await Api.GetAdminProjectsAsync(
            fields: "id,shortName,name",
            cancellationToken: CancellationToken);

        if (projectsResponse.IsSuccess)
        {
            var project = projectsResponse.Data.FirstOrDefault(
                candidate => string.Equals(candidate.ShortName, ProjectShortName, StringComparison.OrdinalIgnoreCase));

            _projectId = project?.Id
                ?? throw new InvalidOperationException(
                    $"Project '{ProjectShortName}' was not found. Set YOUTRACK_PROJECT to an existing short name.");

            return _projectId;
        }

        // No administration access: fall back to an issue that already lives there.
        var issues = (await Api.GetIssuesAsync(
            new GetIssuesParameters
            {
                Query = $"project: {ProjectShortName}",
                Fields = "project(id)",
                Top = 1,
            },
            cancellationToken: CancellationToken)).Data;

        _projectId = issues.FirstOrDefault()?.Project?.Id
            ?? throw new InvalidOperationException(
                $"Could not resolve project '{ProjectShortName}'. Set YOUTRACK_PROJECT to an existing short name.");

        return _projectId;
    }

    /// <summary>The database id of the first issue in the scratch project.</summary>
    public async Task<string> AnyIssueIdAsync()
    {
        if (_issueId is not null)
        {
            return _issueId;
        }

        var issues = (await Api.GetIssuesAsync(
            new GetIssuesParameters
            {
                Query = $"project: {ProjectShortName}",
                Fields = "$type,id,idReadable",
                Top = 1,
            },
            cancellationToken: CancellationToken)).Data;

        _issueId = issues.FirstOrDefault()?.Id
            ?? throw new InvalidOperationException(
                $"Project '{ProjectShortName}' has no issues. Set YOUTRACK_PROJECT to a project with content.");

        return _issueId;
    }

    /// <summary>
    /// Creates a throw-away issue so a scenario can change something without touching real
    /// content. The caller deletes it in a <c>finally</c> block.
    /// </summary>
    public async Task<Issue> CreateProbeIssueAsync(string summary)
    {
        return (await Api.PostIssuesAsync(
            new IssueRequest
            {
                Project = new Project { Id = await ProjectIdAsync() },
                Summary = summary,
                Description = "Created by the YouTrack.DotNet sample and deleted when the scenario finishes.",
            },
            fields: "$type,id,idReadable",
            cancellationToken: CancellationToken)).Data;
    }

    /// <summary>Deletes an entity whose absence is already the desired state.</summary>
    public async Task DeleteIfPresentAsync(Func<Task<ApiResponse>> delete)
    {
        var response = await delete();
        if (!response.IsSuccess && response.StatusCode != HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException(
                response.Error?.Message ?? $"Delete failed with status {(int)response.StatusCode}.");
        }
    }
}