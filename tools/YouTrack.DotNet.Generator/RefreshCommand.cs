using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace YouTrack.DotNet.Generator;

/// <summary>Downloads a raw export, patches it and writes it to the specs directory.</summary>
internal static class RefreshCommand
{
    private const string DefaultServerHost = "youtrack.example.com";

    internal static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        string? url = null;
        var specsDirectory = "specs";

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--url":
                    if (++index >= args.Length)
                    {
                        error.WriteLine("--url needs a value.");
                        return 2;
                    }

                    url = args[index];
                    break;
                case "--specs":
                    if (++index >= args.Length)
                    {
                        error.WriteLine("--specs needs a value.");
                        return 2;
                    }

                    specsDirectory = args[index];
                    break;
                case "-h" or "--help":
                    output.WriteLine(Usage.Text);
                    return 0;
                default:
                    error.WriteLine($"unknown option '{args[index]}'.");
                    error.WriteLine(Usage.Text);
                    return 2;
            }
        }

        url ??= Environment.GetEnvironmentVariable("YOUTRACK_URL");
        if (string.IsNullOrWhiteSpace(url))
        {
            error.WriteLine("refresh needs --url <openapi-url> or the YOUTRACK_URL variable.");
            error.WriteLine(Usage.Text);
            return 2;
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("YouTrack.DotNet.Generator");
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await http.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                error.WriteLine($"GET {url} failed: {(int)response.StatusCode} {response.ReasonPhrase}");
                return 1;
            }

            var document = Parse(await response.Content.ReadAsByteArrayAsync());

            var lint = SpecLint.Analyze(document, fix: true);
            lint.Write(output);
            if (lint.ErrorCount > 0)
            {
                error.WriteLine($"refresh aborted: {lint.ErrorCount} lint error(s); nothing was written.");
                return 2;
            }

            var warnings = new List<string>();
            var counts = SpecPatcher.Patch(document, warnings);
            NormalizeServer(document, warnings);

            var destination = Path.GetFullPath(Path.Combine(specsDirectory, FileName(document)));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            WriteAtomic(destination, SpecDocumentWriter.Render(document, crlf: true));

            var problems = SpecPatcher.FindProblems(document);

            output.WriteLine($"refresh:    {url}");
            output.WriteLine($"api:        {Describe(document)}");
            output.WriteLine($"spec:       {destination}");
            output.WriteLine($"security requirements normalized: {counts.SecurityFixed}");
            output.WriteLine($"credentials removed:              {counts.CredentialsRemoved}");
            output.WriteLine($"discriminators fixed:             {counts.DiscriminatorsFixed}");
            output.WriteLine($"$ref siblings wrapped:            {counts.RefSiblingsWrapped}");
            foreach (var warning in warnings)
            {
                output.WriteLine($"warning:    {warning}");
            }

            output.WriteLine($"problems:   {problems.Count}");
            foreach (var problem in problems)
            {
                output.WriteLine($"  FAIL {problem}");
            }

            return problems.Count == 0 ? 0 : 1;
        }
        catch (Exception exception) when (exception is HttpRequestException
            or TaskCanceledException
            or JsonException
            or InvalidOperationException
            or IOException
            or UnauthorizedAccessException)
        {
            error.WriteLine($"refresh failed: {exception.Message}");
            return 1;
        }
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

    /// <summary>Rewrites the export's server host so the checked-in spec stays installation-neutral.</summary>
    internal static bool NormalizeServer(JsonObject document, List<string> warnings)
    {
        if (document["servers"] is not JsonArray { Count: > 0 } servers ||
            servers[0] is not JsonObject server ||
            StringValue(server["url"]) is not { Length: > 0 } address ||
            !Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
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
            DefaultServerHost,
            authority[hostEnd..],
            address[authorityEnd..]);
        return true;
    }

    private static void WriteAtomic(string destination, string text)
    {
        var temporary = destination + ".tmp";
        File.WriteAllText(temporary, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, destination, overwrite: true);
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

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (Array.IndexOf(invalid, character) < 0)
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