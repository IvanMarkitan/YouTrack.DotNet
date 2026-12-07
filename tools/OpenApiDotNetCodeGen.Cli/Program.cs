using OpenApiDotNetCodeGen;
using OpenApiDotNetCodeGen.Cli;

// The verbs are commands in one tree, so the parsed invocation â€” not args[0] â€” names the one that runs.
var invocation = Cli.Invoke(args, Console.Out);
if (invocation.ExitCode is { } exitCode)
{
    return exitCode;
}

if (invocation.Command == "refresh")
{
    return await RefreshCommand.RunAsync(invocation.Arguments, Console.Out, Console.Error);
}

if (invocation.Command == "validate")
{
    return Validate(invocation.Arguments);
}

if (invocation.Command == "init")
{
    return InitCommand.Run(invocation.Arguments, Console.In, Console.Out, Console.Error);
}

var arguments = new GenerateArguments();
switch (arguments.Parse(invocation.Arguments))
{
    case ParseOutcome.Help:
        Console.Out.WriteLine(Usage.Generate);
        return 0;
    case ParseOutcome.Invalid:
        Console.Error.WriteLine(arguments.Error);
        Console.Error.WriteLine(Usage.Generate);
        return 2;
}

// A run reads the answers init saved from the folder it writes into â€” the --output folder, the sdk
// directory it was given, or the working directory â€” and never from an ancestor. An explicit flag
// wins over the file, and the file wins over the derivation below.
var root = arguments.OutputDirectory is { } outputDirectory
    ? Path.GetFullPath(outputDirectory)
    : arguments.SdkDirectory is { } givenDirectory
        ? Path.GetFullPath(givenDirectory)
        : Directory.GetCurrentDirectory();

var configPath = ProjectDefaults.Find(root);
var specFromConfig = arguments.SpecPath is null;
if (configPath is not null)
{
    try
    {
        arguments.FillFrom(ProjectDefaults.Read(configPath), configPath);
    }
    catch (ProjectDefaultsException exception)
    {
        Console.Error.WriteLine($"{CliStyle.Label("error", Console.Error)}{exception.Message}");
        return 2;
    }
}

if (arguments.ConflictAfterDefaults() is { } conflict)
{
    Console.Error.WriteLine(conflict);
    Console.Error.WriteLine(Usage.Generate);
    return 2;
}

// A --url run downloads the export, patches it and writes it under specs/ before generating, so the
// tree it emits is the one the checked-in document reproduces; the run itself is then the same as a
// run over that file.
string specPath;
if (arguments.Url is { } url)
{
    var fetched = await RefreshService.RefreshAsync(
        url, "specs", arguments.RewriteHost, arguments.RedactScopes);
    CliOutput.WriteLint(fetched.LintFindings, Console.Out);

    if (fetched.Status == RefreshStatus.Rejected)
    {
        var errors = fetched.LintFindings.Count(finding => finding.Severity == LintSeverity.Error);
        Console.Error.WriteLine(
            $"{CliStyle.Label("aborted", Console.Error)}{errors} lint error(s); nothing was written.");
        return 2;
    }

    if (fetched.Destination is not { } downloaded)
    {
        Console.Error.WriteLine(
            $"{CliStyle.Label("error", Console.Error)}{url}: {fetched.Failure?.Message ?? "no document was written"}");
        return 2;
    }

    CliOutput.WritePatch(fetched.Patch, fetched.Warnings, Console.Out);
    Console.Out.WriteLine($"source:     {url}");
    if (fetched.Description is { Length: > 0 } description)
    {
        Console.Out.WriteLine($"export:     {description}");
    }

    foreach (var problem in fetched.Problems)
    {
        Console.Out.WriteLine($"{CliStyle.Label("warning", Console.Out)}{problem}");
    }

    specPath = downloaded;
}
else
{
    var documentedPath = arguments.SpecPath;
    if (documentedPath is null)
    {
        Console.Error.WriteLine("expected <openapi.json|yaml> [sdk-directory] [contracts-directory].");
        Console.Error.WriteLine(Usage.Generate);
        return 2;
    }

    // A document named by the file is relative to that file's folder, so --output can point at the
    // project while the command runs from somewhere else.
    specPath = specFromConfig
        ? Path.GetFullPath(documentedPath, root)
        : Path.GetFullPath(documentedPath);
}

string sdkDirectory;
string? contractsDirectory;
string? projectName = arguments.ProjectName;

if (arguments.SdkDirectory is { } sdkArgument)
{
    sdkDirectory = Path.GetFullPath(sdkArgument);
    // A missing contracts path is derived by the library, which knows the resolved namespace.
    contractsDirectory = arguments.ContractsDirectory is { } explicitContracts
        ? Path.GetFullPath(explicitContracts)
        : null;
    // A pair run keeps the names of the folders it was given, so a saved project name has no say.
    if (!arguments.SplitProjects)
    {
        projectName = null;
    }
}
else
{
    // No SDK path: the working directory, or the folder --output names, is the anchor, so a run in a
    // scratch folder stays there instead of writing into the repository around it. Both layouts name
    // their projects after the saved name, --project-name or that folder and live in
    // <root>/src/<name>Api: the pair puts <name> and <name>.Contracts there, a split run its four
    // dotted projects. --no-container drops that folder and writes them in <root>/src itself.
    var project = projectName ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
    if (project.Length == 0)
    {
        Console.Error.WriteLine(
            $"cannot name a project after the drive root '{root}'; pass an sdk directory, " +
            "--output <folder> or --project-name <name>.");
        Console.Error.WriteLine(Usage.Generate);
        return 2;
    }

    projectName = project;
    var sources = Path.Combine(root, "src");
    if (arguments.SplitProjects)
    {
        sdkDirectory = sources;
        contractsDirectory = null;
    }
    else
    {
        var container = arguments.Container ? Path.Combine(sources, project + "Api") : sources;
        sdkDirectory = Path.Combine(container, project);
        contractsDirectory = Path.Combine(container, project + ".Contracts");
    }
}

var result = CodeGenerator.Generate(
    arguments.ToOptions(specPath, sdkDirectory, contractsDirectory, projectName));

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
    Console.Error.WriteLine(
        $"{CliStyle.Label("aborted", Console.Error)}{errors} lint error(s); nothing was generated.");
    return 2;
}

if (result.Status == GenerationStatus.Failed)
{
    CliOutput.WritePatch(result.Patch, result.Warnings, Console.Out);
    Console.Error.WriteLine($"{CliStyle.Label("error", Console.Error)}{specPath}: {result.Failure?.Message}");
    return 2;
}

CliOutput.WritePatch(result.Patch, result.Warnings, Console.Out);

foreach (var reference in result.UntypedReferences)
{
    Console.Out.WriteLine(
        $"{CliStyle.Label("warning", Console.Out)}$ref '{reference}' is not a component schema; " +
        "mapped to JsonElement.");
}

var featuresDirectory = Path.Combine(result.SdkDirectory, TreeFolders.Features);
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
if (result.JsonSchemaDirectory is { } jsonSchemaDirectory)
{
    Console.WriteLine($"schemas:    {result.JsonSchemaCount} file(s) in {jsonSchemaDirectory}");
}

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

if (result.RemovedScaffoldFiles.Count > 0)
{
    Console.WriteLine($"removed:    {result.RemovedScaffoldFiles.Count} stale scaffold file(s)");
}

if (result.RemovedGeneratedFiles.Count > 0)
{
    Console.WriteLine($"removed:    {result.RemovedGeneratedFiles.Count} stale generated file(s)");
}

return 0;

static int Validate(string[] args)
{
    var parse = Cli.ValidateVerb.Parse(args);
    var documented = args.Length == 1 && parse.Errors.Count == 0
        ? parse.GetValue(Cli.ValidateShape.Document)
        : null;
    if (documented is null || string.IsNullOrWhiteSpace(documented))
    {
        Console.Error.WriteLine(Usage.Validate);
        return 2;
    }

    var path = Path.GetFullPath(documented);
    var result = CodeGenerator.Validate(path);
    if (result.Error is not null)
    {
        Console.Error.WriteLine($"{CliStyle.Label("error", Console.Error)}{path}: {result.Error}");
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