using OpenApiDotNetCodeGen;
using OpenApiDotNetCodeGen.Cli;

if (args.Length > 0 && args[0] == "refresh")
{
    return await RefreshCommand.RunAsync(args[1..], Console.Out, Console.Error);
}

if (args.Length > 0 && args[0] == "validate")
{
    return Validate(args[1..]);
}

var arguments = new GenerateArguments();
switch (arguments.Parse(args))
{
    case ParseOutcome.Help:
        Console.Out.WriteLine(Usage.Text);
        return 0;
    case ParseOutcome.Invalid:
        Console.Error.WriteLine(arguments.Error);
        Console.Error.WriteLine(Usage.Text);
        return 2;
}

var specPath = Path.GetFullPath(arguments.SpecPath!);
var sdkDirectory = Path.GetFullPath(arguments.SdkDirectory!);
var contractsDirectory = Path.GetFullPath(
    arguments.ContractsDirectory is { } explicitContracts
        ? explicitContracts
        : Path.Combine(sdkDirectory, "..", arguments.ResolvedContractsNamespace));

var result = CodeGenerator.Generate(
    arguments.ToOptions(specPath, sdkDirectory, contractsDirectory));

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
    if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0]))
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