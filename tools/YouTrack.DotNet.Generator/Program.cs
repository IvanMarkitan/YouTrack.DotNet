using System.Text.Json;
using System.Text.Json.Nodes;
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

var modelsDirectory = Path.Combine(contractsDirectory, "Models");
var featuresDirectory = Path.Combine(sdkDirectory, "Features");
var modelsStaging = modelsDirectory + ".tmp";
var featuresStaging = featuresDirectory + ".tmp";
var legacyGeneratedDirectory = Path.Combine(sdkDirectory, "Generated");

JsonObject document;
try
{
    document = JsonNode.Parse(File.ReadAllText(specPath)) as JsonObject
        ?? throw new InvalidOperationException("the document is not a JSON object.");
}
catch (Exception exception) when (exception is JsonException
    or IOException
    or UnauthorizedAccessException
    or InvalidOperationException)
{
    Console.Error.WriteLine($"error:      {specPath}: {exception.Message}");
    return 2;
}

try
{
    var lint = SpecLint.Analyze(document, fix: true);
    lint.Write(Console.Out);
    if (lint.ErrorCount > 0)
    {
        Console.Error.WriteLine($"aborted:    {lint.ErrorCount} lint error(s); nothing was generated.");
        return 2;
    }

    var patchWarnings = new List<string>();
    var patchCounts = SpecPatcher.Patch(document, patchWarnings);
    WritePatchSummary(patchCounts, patchWarnings);

    using var fixedDocument = JsonDocument.Parse(document.ToJsonString());
    var spec = SpecLoader.Load(fixedDocument);

    // Emit beside the targets, then swap: a failure leaves the previous tree in place.
    Remove(modelsStaging);
    Remove(featuresStaging);

    new ModelEmitter(spec, modelsStaging).Emit();
    new ApiSurfaceEmitter(featuresStaging).Emit();
    new ApiEndpointsEmitter(spec, featuresStaging).Emit();
    var names = MethodNamer.Assign(spec.Operations);
    new ClientEmitter(spec, featuresStaging, names).Emit();
    new InterfaceEmitter(spec, featuresStaging, names).Emit();

    ReplaceDirectory(modelsStaging, modelsDirectory);
    ReplaceDirectory(featuresStaging, featuresDirectory);
    Remove(legacyGeneratedDirectory);

    foreach (var reference in spec.UntypedReferences.Order(StringComparer.Ordinal))
    {
        Console.Out.WriteLine(
            $"warning:    $ref '{reference}' is not a component schema; mapped to JsonElement.");
    }

    Console.WriteLine($"spec:       {specPath}");
    Console.WriteLine($"base url:   {spec.DefaultBaseUrl}");
    Console.WriteLine($"sdk:        {sdkDirectory}");
    Console.WriteLine($"contracts:  {contractsDirectory}");
    Console.WriteLine($"features:   {featuresDirectory}");
    Console.WriteLine($"models:     {spec.Schemas.Count}");
    Console.WriteLine($"operations: {spec.Operations.Count}");
    return 0;
}
catch (Exception exception)
{
    Remove(modelsStaging);
    Remove(featuresStaging);
    Console.Error.WriteLine($"error:      {specPath}: could not be generated: {exception.Message}");
    return 2;
}

static void WritePatchSummary(SpecPatcher.PatchCounts counts, List<string> warnings)
{
    if (counts != new SpecPatcher.PatchCounts(0, 0, 0, 0))
    {
        Console.Out.WriteLine(
            $"fixed:      patched in memory (security {counts.SecurityFixed}, " +
            $"credentials {counts.CredentialsRemoved}, discriminators {counts.DiscriminatorsFixed}, " +
            $"$ref siblings {counts.RefSiblingsWrapped})");
    }

    foreach (var warning in warnings)
    {
        Console.Out.WriteLine($"warning:    {warning}");
    }
}

static void ReplaceDirectory(string staging, string target)
{
    var parent = Path.GetDirectoryName(target);
    if (!string.IsNullOrEmpty(parent))
    {
        Directory.CreateDirectory(parent);
    }

    Remove(target);
    Directory.Move(staging, target);
}

static void Remove(string path)
{
    if (Directory.Exists(path))
    {
        Directory.Delete(path, recursive: true);
    }
    else if (File.Exists(path))
    {
        File.Delete(path);
    }
}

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