using YouTrack.DotNet.Generator;

if (args.Length > 0 && args[0] == "refresh")
{
    return await RefreshCommand.RunAsync(args[1..], Console.Out, Console.Error);
}

if (args.Length > 0 && args[0] == "validate")
{
    return Validate(args[1..]);
}

var checkSchema = args.Contains("--validate", StringComparer.Ordinal);
args = args.Where(argument => argument != "--validate").ToArray();
if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine(Usage.Text);
    return 2;
}

var specPath = Path.GetFullPath(args[0]);
var sdkDirectory = Path.GetFullPath(args[1]);
var contractsDirectory = Path.GetFullPath(
    args.Length == 3
        ? args[2]
        : Path.Combine(sdkDirectory, "..", "YouTrack.DotNet.Contracts"));

var result = CodeGenerator.Generate(new GenerationOptions
{
    SpecPath = specPath,
    SdkDirectory = sdkDirectory,
    ContractsDirectory = contractsDirectory,
    ValidateAgainstOfficialSchema = checkSchema,
});

if (result.Status == GenerationStatus.SchemaInvalid)
{
    CliOutput.WriteSchemaInvalid(specPath, result.SchemaVersion, result.SchemaFindings, Console.Error);
    return 2;
}

if (result.SchemaChecked)
{
    Console.Out.WriteLine($"schema:     conforms to OpenAPI {result.SchemaVersion}");
}

CliOutput.WriteLint(result.LintFindings, Console.Out);

if (result.Status == GenerationStatus.LintFailed)
{
    var errors = result.LintFindings.Count(finding => finding.Severity == LintSeverity.Error);
    Console.Error.WriteLine($"aborted:    {errors} lint error(s); nothing was generated.");
    return 2;
}

if (result.Status == GenerationStatus.Failed)
{
    CliOutput.WritePatch(result.Patch, result.Warnings, Console.Out);
    Console.Error.WriteLine($"error:      {specPath}: {result.Error}");
    return 2;
}

CliOutput.WritePatch(result.Patch, result.Warnings, Console.Out);

foreach (var reference in result.UntypedReferences)
{
    Console.Out.WriteLine(
        $"warning:    $ref '{reference}' is not a component schema; mapped to JsonElement.");
}

var featuresDirectory = Path.Combine(sdkDirectory, "Features");
Console.WriteLine($"spec:       {specPath}");
Console.WriteLine($"base url:   {result.BaseUrl}");
Console.WriteLine($"sdk:        {sdkDirectory}");
Console.WriteLine($"contracts:  {contractsDirectory}");
Console.WriteLine($"features:   {featuresDirectory}");
Console.WriteLine($"models:     {result.ModelCount}");
Console.WriteLine($"operations: {result.OperationCount}");
return 0;

static int Validate(string[] args)
{
    if (args.Length != 1)
    {
        Console.Error.WriteLine(Usage.Text);
        return 2;
    }

    var path = Path.GetFullPath(args[0]);
    var result = CodeGenerator.Validate(path);
    if (result.Error is not null)
    {
        Console.Error.WriteLine($"error:      {path}: {result.Error}");
        return 2;
    }

    if (result.Conforms)
    {
        Console.Out.WriteLine($"schema:     conforms to OpenAPI {result.Version}");
        Console.WriteLine($"valid:      {path} (OpenAPI {result.Version})");
        return 0;
    }

    CliOutput.WriteSchemaInvalid(path, result.Version, result.Findings, Console.Error);
    return 2;
}

internal static class Usage
{
    internal const string Text = """
        usage: YouTrack.DotNet.Generator <openapi.json|yaml> <sdk-directory> [contracts-directory] [--validate]
               YouTrack.DotNet.Generator validate <openapi.json|yaml>
               YouTrack.DotNet.Generator refresh [--url <openapi-url>] [--specs <directory>]

        The document may be JSON or YAML. Generation reads OpenAPI 3.0.x, 3.1.x and 3.2.x;
        --validate first checks it against the official OpenAPI JSON Schema.

        validate reports whether the document conforms to the official schema and writes nothing.

        refresh downloads a raw YouTrack export, patches it and writes
        <specs>/<platform>_<version>.json:
          --url    OpenAPI export URL (default: the YOUTRACK_URL variable)
          --specs  destination directory (default: specs)
        """;
}