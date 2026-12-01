using YouTrack.DotNet.Generator;

if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("usage: YouTrack.DotNet.Generator <openapi.json> <sdk-directory> [contracts-directory]");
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
var generatedDirectory = Path.Combine(sdkDirectory, "Generated");
foreach (var directory in new[] { modelsDirectory, generatedDirectory })
{
    if (Directory.Exists(directory))
    {
        Directory.Delete(directory, recursive: true);
    }
}

var names = MethodNamer.Assign(spec.Operations);

new ModelEmitter(spec, modelsDirectory).Emit();
new ApiEndpointsEmitter(spec, generatedDirectory).Emit();
new ClientEmitter(spec, generatedDirectory, names).Emit();
new InterfaceEmitter(spec, generatedDirectory, names).Emit();

Console.WriteLine($"spec:       {specPath}");
Console.WriteLine($"base url:   {spec.DefaultBaseUrl}");
Console.WriteLine($"sdk:        {sdkDirectory}");
Console.WriteLine($"contracts:  {contractsDirectory}");
Console.WriteLine($"models:     {spec.Schemas.Count}");
Console.WriteLine($"operations: {spec.Operations.Count}");
return 0;