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
        var stage = RefreshStage.Download;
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
                    Stage = stage,
                    Failure = new RefreshFailure.Download(
                        url,
                        (int)response.StatusCode,
                        response.ReasonPhrase),
                };
            }

            stage = RefreshStage.Read;
            var parsed = Parse(await response.Content.ReadAsByteArrayAsync());
            if (parsed.Failed)
            {
                return Stopped(stage, parsed.Failure!, destination, patch, warnings, findings);
            }

            var document = parsed.Value;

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

            stage = RefreshStage.Patch;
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

            stage = RefreshStage.Name;
            var name = FileName(document);
            if (name.Failed)
            {
                return Stopped(stage, name.Failure!, destination, patch, warnings, findings);
            }

            destination = Path.GetFullPath(Path.Combine(specsDirectory, name.Value));

            stage = RefreshStage.Write;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            WriteAtomic(destination, SpecDocumentWriter.Render(document, crlf: true));

            stage = RefreshStage.Scan;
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
        RefreshStage stage,
        Exception exception,
        string? destination,
        PatchSummary patch,
        IReadOnlyList<string> warnings,
        IReadOnlyList<LintFinding> findings)
    {
        CodeGenFailure failure = stage == RefreshStage.Write && destination is not null
            ? new RefreshFailure.Write(destination, exception.Message)
            : new CodeGenFailure.Unhandled(exception.Message);

        return new RefreshResult
        {
            Status = RefreshStatus.Failed,
            Stage = stage,
            Failure = failure,
            Destination = stage == RefreshStage.Scan ? destination : null,
            Patch = patch,
            Warnings = warnings,
            LintFindings = findings,
        };
    }

    /// <summary>
    /// Builds the result of a stage that answered a failure, keeping what the run had already gathered
    /// so the report still carries the lint findings it saw and the repairs it computed.
    /// </summary>
    internal static RefreshResult Stopped(
        RefreshStage stage,
        ExportFailure failure,
        string? destination,
        PatchSummary patch,
        IReadOnlyList<string> warnings,
        IReadOnlyList<LintFinding> findings) =>
        new()
        {
            Status = RefreshStatus.Failed,
            Stage = stage,
            Failure = failure,
            Destination = stage == RefreshStage.Scan ? destination : null,
            Patch = patch,
            Warnings = warnings,
            LintFindings = findings,
        };

    /// <summary>Names the file after the platform and the API version.</summary>
    internal static Result<string, ExportFailure> FileName(JsonObject document) =>
        Info(document).Bind(NameFrom);

    private static Result<string, ExportFailure> NameFrom(JsonObject info)
    {
        if (StringValue(info["version"])?.Trim() is not { Length: > 0 } version)
        {
            return Result<string, ExportFailure>.Fail(new ExportFailure.NoVersion());
        }

        var platform = StringValue(info["title"])?
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
        if (platform is null)
        {
            return Result<string, ExportFailure>.Fail(new ExportFailure.NoTitle());
        }

        return Sanitize(platform).Bind(name => Sanitize(version).Map(suffix => $"{name}_{suffix}.json"));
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

    /// <summary>Reads the response body as the document it should hold.</summary>
    internal static Result<JsonObject, ExportFailure> Parse(byte[] bytes)
    {
        var text = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])
            ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
            : Encoding.UTF8.GetString(bytes);
        return JsonNode.Parse(text) is JsonObject document
            ? Result<JsonObject, ExportFailure>.Ok(document)
            : Result<JsonObject, ExportFailure>.Fail(new ExportFailure.NotJsonObject());
    }

    private static Result<JsonObject, ExportFailure> Info(JsonObject document) =>
        document["info"] is JsonObject info
            ? Result<JsonObject, ExportFailure>.Ok(info)
            : Result<JsonObject, ExportFailure>.Fail(new ExportFailure.NoInfoBlock());

    /// <summary>
    /// The line that describes the export. It is read only after <see cref="FileName"/> answered a
    /// name, so the info block is there; one that is not describes as an empty line rather than
    /// making the successful path able to fail.
    /// </summary>
    private static string Describe(JsonObject document) =>
        document["info"] is JsonObject info
            ? $"{StringValue(info["title"])} {StringValue(info["version"])}".Trim()
            : string.Empty;

    /// <summary>Drops every character no host's file system accepts and refuses an empty result.</summary>
    private static Result<string, ExportFailure> Sanitize(string value)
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
            ? Result<string, ExportFailure>.Ok(builder.ToString())
            : Result<string, ExportFailure>.Fail(new ExportFailure.UnusableName(value));
    }

    private static string? StringValue(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}