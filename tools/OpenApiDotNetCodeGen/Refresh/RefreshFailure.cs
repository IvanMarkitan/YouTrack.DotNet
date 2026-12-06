namespace OpenApiDotNetCodeGen;

/// <summary>
/// Why a refresh could not fetch or replace a document, as data rather than as a sentence: a case
/// carries the URL, the status or the file, and the CLI puts the detail on the <c>error:</c> line.
/// </summary>
public abstract record RefreshFailure : CodeGenFailure
{
    /// <summary>The server answered, but not with a success status.</summary>
    public sealed record Download(string Url, int StatusCode, string? Reason) : RefreshFailure
    {
        public override string Message => $"GET {Url} failed: {StatusCode} {Reason}";
    }

    /// <summary>The document was fetched and patched, and could not be written over the old one.</summary>
    public sealed record Write(string Destination, string Reason) : RefreshFailure
    {
        public override string Message => $"cannot write '{Destination}': {Reason}";
    }
}