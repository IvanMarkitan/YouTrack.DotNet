using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>Downloads a raw export, patches it and writes it to the specs directory.</summary>
public static class RefreshService
{
    public static async Task<RefreshResult> RefreshAsync(
        string url,
        string specsDirectory,
        string? serverHost = null,
        string? redactScopes = null)
    {
        var stage = RefreshFailure.Download;
        var warnings = new List<string>();
        var patch = new PatchSummary(0, 0, 0, 0);
        IReadOnlyList<LintFinding> findings = [];
        string? destination = null;

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(CodeGenSettings.ToolName);
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await http.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                return new RefreshResult
                {
                    Status = RefreshStatus.Failed,
                    Failure = stage,
                    Error = $"GET {url} failed: {(int)response.StatusCode} {response.ReasonPhrase}",
                };
            }

            stage = RefreshFailure.Read;
            var document = Parse(await response.Content.ReadAsByteArrayAsync());

            var lint = SpecLint.Analyze(document, fix: true);
            findings = lint.Findings;
            if (lint.ErrorCount > 0)
            {
                return new RefreshResult
                {
                    Status = RefreshStatus.Rejected,
                    LintFindings = findings,
                };
            }

            stage = RefreshFailure.Patch;
            var counts = SpecPatcher.Patch(document, warnings, redactScopes);
            patch = new PatchSummary(
                counts.SecurityFixed,
                counts.CredentialsRemoved,
                counts.DiscriminatorsFixed,
                counts.RefSiblingsWrapped);
            if (serverHost is not null)
            {
                NormalizeServer(document, warnings, serverHost);
            }

            stage = RefreshFailure.Name;
            destination = Path.GetFullPath(Path.Combine(specsDirectory, FileName(document)));

            stage = RefreshFailure.Write;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            WriteAtomic(destination, SpecDocumentWriter.Render(document, crlf: true));

            stage = RefreshFailure.Scan;
            var problems = SpecPatcher.FindProblems(document, redactScopes);

            return new RefreshResult
            {
                Status = problems.Count == 0 ? RefreshStatus.Succeeded : RefreshStatus.Problems,
                Destination = destination,
                Description = Describe(document),
                Patch = patch,
                Warnings = warnings,
                Problems = problems,
                LintFindings = findings,
            };
        }
        catch (Exception exception)
        {
            return Failed(stage, exception, destination, patch, warnings, findings);
        }
    }

    /// <summary>
    /// Builds the result of a run that threw, keeping what the run had already gathered, so a failure
    /// still reports the lint findings it saw and the repairs it computed. A write failure names the
    /// file it could not replace, which <see cref="File.Move(string, string, bool)"/> does not.
    /// </summary>
    internal static RefreshResult Failed(
        RefreshFailure failure,
        Exception exception,
        string? destination,
        PatchSummary patch,
        IReadOnlyList<string> warnings,
        IReadOnlyList<LintFinding> findings)
    {
        var message = failure == RefreshFailure.Write && destination is not null
            ? $"cannot write '{destination}': {exception.Message}"
            : exception.Message;

        return new RefreshResult
        {
            Status = RefreshStatus.Failed,
            Failure = failure,
            Error = $"refresh failed: {message}",
            Destination = failure == RefreshFailure.Scan ? destination : null,
            Patch = patch,
            Warnings = warnings,
            LintFindings = findings,
        };
    }

    /// <summary>Names the file after the platform and the API version.</summary>
    internal static string FileName(JsonObject document)
    {
        var info = Info(document);
        if (StringValue(info["version"])?.Trim() is not { Length: > 0 } version)
        {
            throw new InvalidOperationException("the document has no info.version.");
        }

        var platform = StringValue(info["title"])?
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
        if (platform is null)
        {
            throw new InvalidOperationException("the document has no info.title to name the spec after.");
        }

        return $"{Sanitize(platform)}_{Sanitize(version)}.json";
    }

    /// <summary>
    /// Rewrites the export's server host so the checked-in spec stays installation-neutral. A URL the
    /// rewrite cannot read is left as written and named in <paramref name="warnings"/>, so a refresh that
    /// keeps an installation host is never mistaken for one that had none to keep.
    /// </summary>
    internal static bool NormalizeServer(
        JsonObject document,
        List<string> warnings,
        string serverHost)
    {
        if (document["servers"] is not JsonArray { Count: > 0 } servers ||
            servers[0] is not JsonObject server ||
            StringValue(server["url"]) is not { Length: > 0 } address)
        {
            return false;
        }

        // A templated authority never parses, and its host usually lives in a variable default, so
        // the variable, not the URL, is what would have to be rewritten.
        if (address.Contains('{', StringComparison.Ordinal) ||
            address.Contains('}', StringComparison.Ordinal))
        {
            warnings.Add(
                "servers[0].url is a template; left untouched, so a variables.<name>.default may still name the export host");
            return false;
        }

        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            warnings.Add($"servers[0].url '{address}' is not an absolute URL; left untouched");
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            warnings.Add($"servers[0].url uses the '{uri.Scheme}' scheme; left untouched");
            return false;
        }

        var authorityStart = address.IndexOf("://", StringComparison.Ordinal) + 3;
        var authorityEnd = address.IndexOfAny(['/', '?', '#'], authorityStart);
        if (authorityEnd < 0)
        {
            authorityEnd = address.Length;
        }

        var authority = address[authorityStart..authorityEnd];
        if (authority.Contains('@'))
        {
            warnings.Add("servers[0].url carries user information; left untouched");
            return false;
        }

        var hostEnd = authority.StartsWith('[') ? authority.IndexOf(']') + 1 : authority.IndexOf(':');
        if (hostEnd <= 0)
        {
            hostEnd = authority.Length;
        }

        server["url"] = string.Concat(
            address[..authorityStart],
            serverHost,
            authority[hostEnd..],
            address[authorityEnd..]);
        return true;
    }

    /// <summary>
    /// Writes through a sibling and a move, and takes the sibling out again when either step fails, so a
    /// refresh that cannot replace the spec leaves the previous file and nothing else behind.
    /// </summary>
    internal static void WriteAtomic(string destination, string text)
    {
        var temporary = destination + ".tmp";
        try
        {
            File.WriteAllText(temporary, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporary, destination, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception)
            {
                // The write failure is what the caller reports; a sibling that cannot be removed either
                // must not replace it with a second exception.
            }

            throw;
        }
    }

    private static JsonObject Parse(byte[] bytes)
    {
        var text = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])
            ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
            : Encoding.UTF8.GetString(bytes);
        return JsonNode.Parse(text) as JsonObject
            ?? throw new InvalidOperationException("the response is not a JSON object.");
    }

    private static JsonObject Info(JsonObject document) =>
        document["info"] as JsonObject
        ?? throw new InvalidOperationException("the document has no info block.");

    private static string Describe(JsonObject document)
    {
        var info = Info(document);
        return $"{StringValue(info["title"])} {StringValue(info["version"])}".Trim();
    }

    /// <summary>Drops every character no host's file system accepts and refuses an empty result.</summary>
    private static string Sanitize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (!FileNameRules.IsReserved(character))
            {
                builder.Append(character);
            }
        }

        return builder.Length > 0
            ? builder.ToString()
            : throw new InvalidOperationException($"'{value}' cannot be used in a file name.");
    }

    private static string? StringValue(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}