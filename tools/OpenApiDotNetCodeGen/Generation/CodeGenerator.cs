using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The library entry point: reads one document, repairs and lints it, then emits the client tree.
/// It reports findings and counts; printing them and choosing an exit code belongs to the CLI.
/// </summary>
public static class CodeGenerator
{
    public static GenerationResult Generate(GenerationOptions options)
    {
        JsonObject document;
        try
        {
            document = SpecDocument.Load(options.SpecPath);
        }
        catch (Exception exception) when (exception is
            IOException
            or UnauthorizedAccessException
            or InvalidOperationException)
        {
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = exception.Message,
            };
        }

        var schemaVersion = SpecSchemaValidator.VersionOf(document);
        if (options.ValidateAgainstOfficialSchema)
        {
            var schemaFindings = SpecSchemaValidator.Validate(document);
            if (schemaFindings.Count > 0)
            {
                return new GenerationResult
                {
                    Status = GenerationStatus.SchemaInvalid,
                    SchemaChecked = true,
                    SchemaVersion = schemaVersion ?? "unknown",
                    SchemaFindings = schemaFindings,
                };
            }
        }

        CodeGenSettings settings;
        try
        {
            settings = CodeGenSettings.From(options);
        }
        catch (ArgumentException exception)
        {
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = exception.Message,
            };
        }

        var contractsDirectory = options.ContractsDirectory
            ?? Path.Combine(options.SdkDirectory, "..", settings.ContractsNamespace);
        var modelsDirectory = Path.Combine(contractsDirectory, "Models");
        var featuresDirectory = Path.Combine(options.SdkDirectory, "Features");
        var modelsStaging = modelsDirectory + ".tmp";
        var featuresStaging = featuresDirectory + ".tmp";
        var warnings = new List<string>();
        LintReport? lint = null;
        var patch = new PatchSummary(0, 0, 0, 0);

        try
        {
            lint = SpecLint.Analyze(document, fix: true, settings.FallbackBaseUrl);
            if (lint.ErrorCount > 0)
            {
                return new GenerationResult
                {
                    Status = GenerationStatus.LintFailed,
                    SchemaChecked = options.ValidateAgainstOfficialSchema,
                    SchemaVersion = schemaVersion,
                    LintFindings = lint.Findings,
                };
            }

            var counts = SpecPatcher.Patch(document, warnings);
            patch = new PatchSummary(
                counts.SecurityFixed,
                counts.CredentialsRemoved,
                counts.DiscriminatorsFixed,
                counts.RefSiblingsWrapped);

            using var fixedDocument = JsonDocument.Parse(document.ToJsonString());
            var spec = SpecLoader.Load(fixedDocument, settings.FallbackBaseUrl);

            // Emit beside the targets, then swap: a failure leaves the previous tree in place.
            OutputTree.Remove(modelsStaging);
            OutputTree.Remove(featuresStaging);

            new ModelEmitter(spec, modelsStaging, warnings, settings).Emit();
            new ApiSurfaceEmitter(featuresStaging, settings).Emit();
            new ApiEndpointsEmitter(spec, featuresStaging, settings).Emit();
            var names = OperationNaming.Assign(spec.Operations);
            new ClientEmitter(spec, featuresStaging, names, settings).Emit();
            new InterfaceEmitter(spec, featuresStaging, names, settings).Emit();

            OutputTree.Replace(modelsStaging, modelsDirectory);
            OutputTree.Replace(featuresStaging, featuresDirectory);
            OutputTree.Remove(Path.Combine(options.SdkDirectory, "Generated"));

            return new GenerationResult
            {
                Status = GenerationStatus.Succeeded,
                SchemaChecked = options.ValidateAgainstOfficialSchema,
                SchemaVersion = schemaVersion,
                LintFindings = lint.Findings,
                Patch = patch,
                Warnings = warnings,
                UntypedReferences = spec.UntypedReferences.Order(StringComparer.Ordinal).ToList(),
                BaseUrl = spec.DefaultBaseUrl,
                ModelCount = spec.Schemas.Count(static schema => !schema.MapsToJsonElement),
                OperationCount = spec.Operations.Count,
            };
        }
        catch (Exception exception)
        {
            OutputTree.Remove(modelsStaging);
            OutputTree.Remove(featuresStaging);
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = $"could not be generated: {exception.Message}",
                LintFindings = lint?.Findings ?? [],
                Patch = patch,
                Warnings = warnings,
            };
        }
    }

    /// <summary>Checks a document against the official schema without writing anything.</summary>
    public static SpecValidationResult Validate(string specPath)
    {
        JsonObject document;
        try
        {
            document = SpecDocument.Load(specPath);
        }
        catch (Exception exception) when (exception is
            IOException
            or UnauthorizedAccessException
            or InvalidOperationException)
        {
            return new SpecValidationResult { Error = exception.Message };
        }

        return new SpecValidationResult
        {
            Version = SpecSchemaValidator.VersionOf(document) ?? "unknown",
            Findings = SpecSchemaValidator.Validate(document),
        };
    }
}