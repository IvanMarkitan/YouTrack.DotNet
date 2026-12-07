namespace OpenApiDotNetCodeGen.Cli;

/// <summary>Parses the refresh options, then prints what <see cref="RefreshService"/> did.</summary>
internal static class RefreshCommand
{
    internal static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        var scan = Cli.Scan(args, Cli.RefreshShape.Arity);
        switch (scan.Outcome)
        {
            case ParseOutcome.Help:
                output.WriteLine(Usage.Refresh);
                return 0;
            case ParseOutcome.Invalid:
                error.WriteLine(scan.Error);
                error.WriteLine(Usage.Refresh);
                return 2;
        }

        var parse = Cli.RefreshVerb.Parse(args);
        if (parse.Errors.Count > 0)
        {
            error.WriteLine(parse.Errors[0].Message);
            error.WriteLine(Usage.Refresh);
            return 2;
        }

        var url = parse.GetValue(Cli.RefreshShape.Url);
        var specsDirectory = parse.GetValue(Cli.RefreshShape.Specs) ?? "specs";
        var rewriteHost = parse.GetValue(Cli.RefreshShape.RewriteHost);
        var redactScopes = parse.GetValue(Cli.RefreshShape.RedactScopes);

        url ??= Environment.GetEnvironmentVariable("OPENAPI_URL");
        if (string.IsNullOrWhiteSpace(url))
        {
            error.WriteLine("refresh needs --url <openapi-url> or the OPENAPI_URL variable.");
            error.WriteLine(Usage.Refresh);
            return 2;
        }

        if (string.IsNullOrWhiteSpace(specsDirectory))
        {
            error.WriteLine("--specs needs a destination folder.");
            error.WriteLine(Usage.Refresh);
            return 2;
        }

        if (rewriteHost is not null &&
            (rewriteHost.Contains("://", StringComparison.Ordinal) ||
             rewriteHost.Contains('/') ||
             rewriteHost.Contains('\\') ||
             string.IsNullOrWhiteSpace(rewriteHost)))
        {
            error.WriteLine("--rewrite-host takes a host[:port], not a URL.");
            error.WriteLine(Usage.Refresh);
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