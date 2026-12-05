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
string sdkDirectory;
string? contractsDirectory;

if (arguments.SdkDirectory is { } sdkArgument)
{
    sdkDirectory = Path.GetFullPath(sdkArgument);
    // A missing contracts path is derived by the library, which knows the resolved namespace.
    contractsDirectory = arguments.ContractsDirectory is { } explicitContracts
        ? Path.GetFullPath(explicitContracts)
        : null;
}
else
{
    // No SDK path: name the project after the repository folder and write it under src/, the
    // layout this repository uses, so a bare run needs only the document. A split run names its
    // container after the service instead, so src/ itself is its root.
    if (RepositoryRoot() is not { } root)
    {
        Console.Error.WriteLine(
            "no sdk directory was given and no .git entry was found above " +
            $"'{Directory.GetCurrentDirectory()}'.");
        Console.Error.WriteLine(Usage.Text);
        return 2;
    }

    var sources = Path.Combine(root, "src");
    if (arguments.SplitProjects)
    {
        sdkDirectory = sources;
        contractsDirectory = null;
    }
    else
    {
        var project = Path.GetFileName(root);
        sdkDirectory = Path.Combine(sources, project);
        contractsDirectory = Path.Combine(sources, project + ".Contracts");
    }
}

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

var featuresDirectory = Path.Combine(result.SdkDirectory, "Features");
Console.WriteLine($"spec:       {specPath}");
Console.WriteLine($"base url:   {result.BaseUrl}");
if (result.ApiDirectory is { } apiDirectory)
{
    Console.WriteLine($"api:        {apiDirectory}");
}

Console.WriteLine($"sdk:        {result.SdkDirectory}");
Console.WriteLine($"contracts:  {result.ContractsDirectory}");
if (result.ConsumerDirectory is { } consumerDirectory)
{
    Console.WriteLine($"consumer:   {consumerDirectory}");
}

if (result.SolutionFile is { } solutionFile)
{
    Console.WriteLine($"solution:   {solutionFile}");
}

Console.WriteLine($"features:   {featuresDirectory}");
Console.WriteLine($"models:     {result.ModelCount}");
Console.WriteLine($"operations: {result.OperationCount}");

if (result.ModelDomainsPolicy is { } modelDomainsPolicy)
{
    Console.WriteLine($"policy:     {modelDomainsPolicy}");
}

if (result.LargestModelFolder is { } largestFolder)
{
    Console.WriteLine(
        $"folders:    {result.ModelFolderCount} folder(s), {result.SingleModelFolderCount} holding one " +
        $"(largest {largestFolder}, {result.LargestModelFolderCount})");
}

if (result.ModelDomainsFile is { } modelDomainsFile)
{
    Console.WriteLine($"domains:    {result.ModelDomainRuleCount} rule(s) in {modelDomainsFile}");
}

if (result.ScaffoldedFiles.Count > 0 || result.KeptScaffoldFiles.Count > 0)
{
    Console.WriteLine(
        $"scaffold:   wrote {result.ScaffoldedFiles.Count} file(s), " +
        $"kept {result.KeptScaffoldFiles.Count}");
}

return 0;

/// <summary>The nearest ancestor of the working directory that holds a <c>.git</c> entry.</summary>
static string? RepositoryRoot()
{
    for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
         directory is not null;
         directory = directory.Parent)
    {
        if (Directory.Exists(Path.Combine(directory.FullName, ".git")) ||
            File.Exists(Path.Combine(directory.FullName, ".git")))
        {
            return directory.FullName;
        }
    }

    return null;
}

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