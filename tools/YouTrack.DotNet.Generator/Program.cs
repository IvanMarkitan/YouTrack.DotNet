using YouTrack.DotNet.Generator;

if (args.Length > 0 && args[0] == "refresh")
{
    return await RefreshCommand.RunAsync(args[1..], Console.Out, Console.Error);
}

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
var spec = SpecLoader.Load(specPath);

var modelsDirectory = Path.Combine(contractsDirectory, "Models");
var featuresDirectory = Path.Combine(sdkDirectory, "Features");
var legacyGeneratedDirectory = Path.Combine(sdkDirectory, "Generated");
foreach (var directory in new[] { modelsDirectory, featuresDirectory, legacyGeneratedDirectory })
{
    if (Directory.Exists(directory))
    {
        Directory.Delete(directory, recursive: true);
    }
}

var names = MethodNamer.Assign(spec.Operations);

new ModelEmitter(spec, modelsDirectory).Emit();
new ApiSurfaceEmitter(featuresDirectory).Emit();
new ApiEndpointsEmitter(spec, featuresDirectory).Emit();
new ClientEmitter(spec, featuresDirectory, names).Emit();
new InterfaceEmitter(spec, featuresDirectory, names).Emit();

Console.WriteLine($"spec:       {specPath}");
Console.WriteLine($"base url:   {spec.DefaultBaseUrl}");
Console.WriteLine($"sdk:        {sdkDirectory}");
Console.WriteLine($"contracts:  {contractsDirectory}");
Console.WriteLine($"features:   {featuresDirectory}");
Console.WriteLine($"models:     {spec.Schemas.Count}");
Console.WriteLine($"operations: {spec.Operations.Count}");
return 0;

internal static class Usage
{
    internal const string Text = """
        usage: YouTrack.DotNet.Generator <openapi.json> <sdk-directory> [contracts-directory]
               YouTrack.DotNet.Generator refresh [--url <openapi-url>] [--specs <directory>]

        refresh downloads a raw YouTrack export, patches it and writes
        <specs>/<platform>_<version>.json:
          --url    OpenAPI export URL (default: the YOUTRACK_URL variable)
          --specs  destination directory (default: specs)
        """;
}