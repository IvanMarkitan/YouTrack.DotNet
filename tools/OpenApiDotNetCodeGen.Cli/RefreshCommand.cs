namespace OpenApiDotNetCodeGen.Cli;

/// <summary>Parses the refresh options, then prints what <see cref="RefreshService"/> did.</summary>
internal static class RefreshCommand
{
    internal static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        string? url = null;
        string? rewriteHost = null;
        string? redactScopes = null;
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
                case "--rewrite-host":
                    if (++index >= args.Length)
                    {
                        error.WriteLine("--rewrite-host needs a value.");
                        return 2;
                    }

                    rewriteHost = args[index];
                    break;
                case "--redact-scopes":
                    if (++index >= args.Length)
                    {
                        error.WriteLine("--redact-scopes needs a value.");
                        return 2;
                    }

                    redactScopes = args[index];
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

        url ??= Environment.GetEnvironmentVariable("OPENAPI_URL");
        if (string.IsNullOrWhiteSpace(url))
        {
            error.WriteLine("refresh needs --url <openapi-url> or the OPENAPI_URL variable.");
            error.WriteLine(Usage.Text);
            return 2;
        }

        if (rewriteHost is not null &&
            (rewriteHost.Contains("://", StringComparison.Ordinal) ||
             rewriteHost.Contains('/') ||
             rewriteHost.Contains('\\') ||
             string.IsNullOrWhiteSpace(rewriteHost)))
        {
            error.WriteLine("--rewrite-host takes a host[:port], not a URL.");
            error.WriteLine(Usage.Text);
            return 2;
        }

        var result = await RefreshService.RefreshAsync(url, specsDirectory, rewriteHost, redactScopes);

        CliOutput.WriteLint(result.LintFindings, output);

        if (result.Status == RefreshStatus.Rejected)
        {
            var errors = result.LintFindings.Count(finding => finding.Severity == LintSeverity.Error);
            error.WriteLine($"refresh aborted: {errors} lint error(s); nothing was written.");
            return 2;
        }

        if (result.Status == RefreshStatus.Failed)
        {
            if (result.Destination is not null)
            {
                output.WriteLine($"spec:       {result.Destination}");
            }

            CliOutput.WritePatch(result.Patch, result.Warnings, output);
            if (result.Stage != RefreshStage.None)
            {
                error.WriteLine($"failed:     {CliOutput.FailureWord(result.Stage)}");
            }

            // The download stage's line has never carried the prefix, so it keeps its shape.
            error.WriteLine(result.Failure is RefreshFailure.Download
                ? result.Failure.Message
                : $"refresh failed: {result.Failure?.Message}");
            return 1;
        }

        output.WriteLine($"refresh:    {url}");
        output.WriteLine($"api:        {result.Description}");
        output.WriteLine($"spec:       {result.Destination}");
        if (result.Destination is { } destination)
        {
            var modelDomains = SpecCompanionFile.ModelDomains(destination);
            if (File.Exists(modelDomains))
            {
                output.WriteLine($"domains:    {modelDomains}");
            }
        }
        output.WriteLine($"security requirements normalized: {result.Patch.SecurityFixed}");
        output.WriteLine($"credentials removed:              {result.Patch.CredentialsRemoved}");
        output.WriteLine($"discriminators fixed:             {result.Patch.DiscriminatorsFixed}");
        output.WriteLine($"$ref siblings wrapped:            {result.Patch.RefSiblingsWrapped}");
        foreach (var warning in result.Warnings)
        {
            output.WriteLine($"{CliStyle.Label("warning", output)}{warning}");
        }

        output.WriteLine($"problems:   {result.Problems.Count}");
        foreach (var problem in result.Problems)
        {
            output.WriteLine($"  FAIL {problem}");
        }

        return result.Problems.Count == 0 ? 0 : 1;
    }
}