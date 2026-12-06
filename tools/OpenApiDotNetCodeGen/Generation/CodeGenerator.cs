using System.Text;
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
            var loaded = SpecDocument.Load(options.SpecPath);
            if (loaded.Failed)
            {
                return new GenerationResult
                {
                    Status = GenerationStatus.Failed,
                    Error = loaded.Failure!.Message,
                };
            }

            document = loaded.Value;
        }
        catch (Exception exception)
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

        // After the schema check, which reads the document the user wrote: a reference to another
        // file is imported so the lint and the loader read the whole of a split document.
        var resolved = SpecReferences.Resolve(document, options.SpecPath);
        if (resolved.Failed)
        {
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                SchemaChecked = options.ValidateAgainstOfficialSchema,
                SchemaVersion = schemaVersion,
                Error = resolved.Failure!.Message,
            };
        }

        SpecNames identity;
        try
        {
            identity = SpecIdentity.Resolve(options, document);
        }
        catch (InvalidOperationException exception)
        {
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = exception.Message,
            };
        }

        var policy = ModelDomainPolicy.For(
            options.ModelDomains,
            options.FallbackModelDomain,
            options.SpecPath);
        if (policy.Failed)
        {
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = policy.Failure!.Message,
            };
        }

        var domains = policy.Value;
        var direction = new ModelDirection();
        string? modelDomainsPolicy = null;
        var output = ValidateModelDomainsOutput(options);
        if (output.Failed)
        {
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = output.Failure!.Message,
            };
        }

        var modelDomainsFile = output.Value;

        // A document without a server still gets a base URL to report and to generate against: the
        // caller's value, or a reserved example.com host named after the service.
        var fallbackBaseUrl =
            options.FallbackBaseUrl ?? SpecIdentity.PlaceholderBaseUrl(identity.ServiceName);

        var build = CodeGenSettings.From(options, identity, domains, direction);
        if (build.Failed)
        {
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = build.Failure!.Message,
            };
        }

        var settings = build.Value;
        string sdkDirectory;
        string? apiDirectory = null;
        string? consumerDirectory = null;
        string? solutionName = null;
        string contractsDirectory;
        try
        {
            sdkDirectory = options.SdkDirectory;
            if (options.SplitProjects)
            {
                // The sdk path is the root: <name>Api is the folder that holds the projects, so the
                // tree reads <root>/<name>Api/<name>.Api and its siblings. A chosen project name wins,
                // then a bare run's folder; an explicitly given root keeps the document's name. A run
                // with no container writes the four projects straight into the root itself.
                var name = options.ProjectName ?? identity.ServiceName;
                var root = Path.GetFullPath(options.SdkDirectory);
                var container = options.Container ? Path.Combine(root, name + "Api") : root;
                solutionName = options.Container ? name + "Api" : name;
                apiDirectory = Path.Combine(container, name + ".Api");
                sdkDirectory = Path.Combine(container, name + ".Sdk");
                contractsDirectory = Path.Combine(container, name + ".Contracts");
                consumerDirectory = Path.Combine(container, name + ".Consumer");
            }
            else
            {
                contractsDirectory = Path.GetFullPath(
                    options.ContractsDirectory
                        ?? Path.Combine(options.SdkDirectory, "..", settings.ContractsNamespace));
            }
        }
        catch (ArgumentException exception)
        {
            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = exception.Message,
            };
        }
        var modelsDirectory = Path.Combine(contractsDirectory, "Models");
        var featuresDirectory = Path.Combine(sdkDirectory, "Features");
        var endpointsDirectory = apiDirectory is null ? null : Path.Combine(apiDirectory, "Features");
        var modelsStaging = modelsDirectory + ".tmp";
        var featuresStaging = featuresDirectory + ".tmp";
        var endpointsStaging = endpointsDirectory is null ? null : endpointsDirectory + ".tmp";

        string? jsonSchemaDirectory = null;
        string? jsonSchemaStaging = null;
        if (options.JsonSchemaDirectory is { } jsonSchema)
        {
            try
            {
                jsonSchemaDirectory = Path.GetFullPath(jsonSchema);
            }
            catch (Exception exception)
                when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return new GenerationResult
                {
                    Status = GenerationStatus.Failed,
                    Error = $"json schema: '{jsonSchema}' is not a usable path: {exception.Message}",
                };
            }

            // A destination that holds, or sits inside, a tree the run swaps would be deleted by
            // that swap, so the two can never name the same folder.
            foreach (var tree in new[] { modelsDirectory, featuresDirectory, endpointsDirectory })
            {
                if (tree is not null && Overlaps(jsonSchemaDirectory, tree))
                {
                    return new GenerationResult
                    {
                        Status = GenerationStatus.Failed,
                        Error =
                            $"json schema: '{jsonSchema}' overlaps the generated tree '{tree}'; " +
                            "choose another folder.",
                    };
                }
            }

            jsonSchemaStaging = jsonSchemaDirectory + ".tmp";
        }

        var warnings = new List<string>();
        LintReport? lint = null;
        var patch = new PatchSummary(0, 0, 0, 0);

        // The document decides these before the swap, so a run that fails while swapping reports them.
        string? baseUrl = null;
        var modelCount = 0;
        var operationCount = 0;
        var jsonSchemaCount = 0;
        IReadOnlyList<string> untypedReferences = [];

        try
        {
            lint = SpecLint.Analyze(document, fix: true, fallbackBaseUrl);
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
            var spec = SpecLoader.Load(fixedDocument, options.FallbackBaseUrl);

            // The roots decide the folder of the models they name, so they are read before anything
            // is written and before the policy line describes the layout.
            direction.Read(spec);
            modelDomainsPolicy = options.ModelDomainSelector is null
                ? DescribeModelDomains(domains, direction)
                : null;

            // The placeholder is only for reporting and for relative routes; a package must not ship it.
            var placeholder = spec.DefaultBaseUrl is null && options.FallbackBaseUrl is null;
            baseUrl = spec.DefaultBaseUrl ?? fallbackBaseUrl;
            modelCount = spec.Schemas.Count(static schema => !schema.MapsToJsonElement && !schema.IsScalarRoot);
            operationCount = spec.Operations.Count;

            // A strict run refuses the fallback the warning would report, before anything is written.
            if (options.StrictModelDomains && options.ModelDomainSelector is null &&
                UnmatchedModelDomains(spec, domains, direction) is { Count: > 0 } unmatched)
            {
                return new GenerationResult
                {
                    Status = GenerationStatus.Failed,
                    Error =
                        $"strict model domains: {unmatched.Count} model(s) match no rule and would be " +
                        $"written to '{domains.Fallback}': {string.Join(", ", unmatched.Take(10))}" +
                        (unmatched.Count > 10 ? $" and {unmatched.Count - 10} more" : string.Empty) +
                        ". Add a rule or drop --strict-model-domains.",
                    LintFindings = lint.Findings,
                    Patch = patch,
                    ModelCount = modelCount,
                    OperationCount = operationCount,
                    ModelDomainsPolicy = modelDomainsPolicy,
                };
            }

            // The scaffolded client carries a DefaultBaseUrl constant, so it needs a real URL.
            if (options.Scaffold && placeholder)
            {
                return new GenerationResult
                {
                    Status = GenerationStatus.Failed,
                    Error = "the document has no absolute servers[0].url and no base URL was given; " +
                            "a scaffolded client needs a real one.",
                    LintFindings = lint.Findings,
                    Patch = patch,
                    ModelCount = modelCount,
                    OperationCount = operationCount,
                    ModelDomainsPolicy = modelDomainsPolicy,
                };
            }

            // Emit beside the targets, then swap: a failure leaves the previous tree in place.
            OutputTree.Remove(modelsStaging);
            OutputTree.Remove(featuresStaging);
            if (endpointsStaging is not null)
            {
                OutputTree.Remove(endpointsStaging);
            }

            if (jsonSchemaStaging is not null)
            {
                OutputTree.Remove(jsonSchemaStaging);
            }

            OutputTree.Remove(Path.Combine(sdkDirectory, "Generated"));

            // The interfaces, endpoint constants and shared surface belong to the Api project in a
            // split run; without it they share the SDK tree with the client, as they always have.
            var surfaceStaging = endpointsStaging ?? featuresStaging;

            var sources = new List<GeneratedSource>();
            var modelPlan = ModelPlan.From(spec);
            var (modelSources, modelWarnings) =
                ModelEmitter.Emit(spec, modelsStaging, modelPlan, settings);
            sources.AddRange(modelSources);
            warnings.AddRange(modelWarnings);
            var names = OperationNaming.Assign(spec.Operations);
            var (parameterSources, parameterRecords) =
                ParameterGroup.Emit(spec, modelsStaging, names, settings);
            sources.AddRange(parameterSources);
            if (jsonSchemaStaging is not null)
            {
                var schemaSources = new JsonSchemaEmitter(spec, jsonSchemaStaging, warnings, settings).Emit();
                jsonSchemaCount = schemaSources.Count;
                sources.AddRange(schemaSources);
            }

            sources.AddRange(
                new ApiSurfaceEmitter(surfaceStaging, settings, namesClient: apiDirectory is null).Emit());
            sources.AddRange(new ApiEndpointsEmitter(spec, surfaceStaging, settings).Emit());
            var security = SecurityPlan.For(spec, warnings);
            sources.AddRange(new ClientEmitter(spec, featuresStaging, names, settings, security).Emit());
            sources.AddRange(new InterfaceEmitter(spec, surfaceStaging, names, settings).Emit());

            // The hoisted parameter defaults are one type shared by every slice, so they live in a
            // file of their own. A split run keeps a copy in each project that names them.
            var parameterDefaults = ParameterDefaults.For(spec.Operations).Declarations;
            sources.AddRange(ParameterDefaults.Emit(featuresStaging, settings, parameterDefaults));
            if (!string.Equals(surfaceStaging, featuresStaging, StringComparison.OrdinalIgnoreCase))
            {
                sources.AddRange(ParameterDefaults.Emit(surfaceStaging, settings, parameterDefaults));
            }

            // Every stage above answered with data; this is the run's only write.
            WriteSources(sources);

            untypedReferences = spec.UntypedReferences.Order(StringComparer.Ordinal).ToList();

            // Read from the staged tree, so the rule file and the folder counts only ever describe a
            // layout that then replaces the target: a failed write leaves the previous tree in place.
            // A parameter record is not a schema, so no rule file names it and no folder count of
            // the document's models includes it.
            var emitted = ModelDomainFile.Read(modelsStaging, settings.FileSuffix);
            if (parameterRecords.Count > 0)
            {
                emitted = emitted
                    .Where(model => !parameterRecords.Contains(model.Type, StringComparer.Ordinal))
                    .ToList();
            }
            var modelDomainRuleCount = modelDomainsFile switch
            {
                null => 0,
                _ when options.CompactModelDomains => ModelDomainFile.WriteCompact(modelDomainsFile, emitted),
                _ => ModelDomainFile.Write(modelDomainsFile, emitted),
            };

            var folders = emitted
                .GroupBy(static model => model.Folder, StringComparer.Ordinal)
                .OrderByDescending(static group => group.Count())
                .ThenBy(static group => group.Key, StringComparer.Ordinal)
                .ToList();
            var largest = folders.FirstOrDefault();

            var swaps = new List<(string Staging, string Target)>
            {
                (modelsStaging, modelsDirectory),
                (featuresStaging, featuresDirectory),
            };
            if (endpointsStaging is not null && endpointsDirectory is not null)
            {
                swaps.Add((endpointsStaging, endpointsDirectory));
            }

            if (jsonSchemaStaging is not null && jsonSchemaDirectory is not null)
            {
                swaps.Add((jsonSchemaStaging, jsonSchemaDirectory));
            }

            var kept = OutputTree.ReplaceAll([.. swaps]);
            warnings.AddRange(kept.Select(path => $"the previous tree is kept at '{path}'"));

            // What the swapped trees hold now: the record covers them, so a tree a later run stops
            // writing (a dropped --json-schema, say) can be pruned file by file.
            var generated = new List<string>();
            foreach (var tree in new[] { modelsDirectory, featuresDirectory, endpointsDirectory })
            {
                if (tree is not null)
                {
                    generated.AddRange(Directory.EnumerateFiles(tree, "*", SearchOption.AllDirectories));
                }
            }

            if (jsonSchemaDirectory is not null)
            {
                generated.AddRange(
                    Directory.EnumerateFiles(jsonSchemaDirectory, "*", SearchOption.AllDirectories));
            }

            var scaffolded = new List<string>();
            var keptScaffold = new List<string>();
            var scaffoldProduced = new List<string>();
            var scaffoldOwned = new List<(string Path, string Sha256)>();
            string? solutionFile = null;
            string? manifestFile = null;
            IReadOnlyList<string> removedScaffold = [];
            IReadOnlyList<string> removedGenerated = [];
            if (options.Scaffold)
            {
                solutionFile = ProjectScaffolder.Write(
                    settings,
                    options,
                    sdkDirectory,
                    apiDirectory,
                    contractsDirectory,
                    consumerDirectory,
                    baseUrl!,
                    scaffolded,
                    keptScaffold,
                    scaffoldProduced,
                    scaffoldOwned,
                    warnings,
                    solutionName);

                manifestFile = OutputManifest.PathFor(solutionFile);
                var owned = new Dictionary<string, string>(OutputManifest.PathComparer);
                foreach (var (path, hash) in scaffoldOwned)
                {
                    owned[OutputManifest.Relative(manifestFile, path)] = hash;
                }

                var removed = OutputManifest.Sync(
                    manifestFile,
                    scaffoldProduced
                        .Select(path => OutputManifest.Relative(manifestFile, path))
                        .ToList(),
                    owned,
                    generated
                        .Select(path => OutputManifest.Relative(manifestFile, path))
                        .ToList(),
                    options.Clean,
                    warnings);
                removedScaffold = removed.Scaffold;
                removedGenerated = removed.Generated;
            }

            return new GenerationResult
            {
                Status = GenerationStatus.Succeeded,
                SchemaChecked = options.ValidateAgainstOfficialSchema,
                SchemaVersion = schemaVersion,
                LintFindings = lint.Findings,
                Patch = patch,
                Warnings = warnings,
                UntypedReferences = untypedReferences,
                ScaffoldedFiles = scaffolded,
                KeptScaffoldFiles = keptScaffold,
                RemovedScaffoldFiles = removedScaffold,
                RemovedGeneratedFiles = removedGenerated,
                OutputManifestFile = manifestFile,
                SolutionFile = solutionFile,
                BaseUrl = baseUrl ?? string.Empty,
                ModelCount = modelCount,
                OperationCount = operationCount,
                ContractsDirectory = contractsDirectory,
                SdkDirectory = sdkDirectory,
                ApiDirectory = apiDirectory,
                ConsumerDirectory = consumerDirectory,
                ModelDomainsFile = modelDomainsFile,
                ModelDomainRuleCount = modelDomainRuleCount,
                ModelDomainsPolicy = modelDomainsPolicy,
                ModelFolderCount = folders.Count,
                SingleModelFolderCount = folders.Count(static group => group.Count() == 1),
                LargestModelFolder = largest?.Key,
                LargestModelFolderCount = largest?.Count() ?? 0,
                JsonSchemaDirectory = jsonSchemaDirectory,
                JsonSchemaCount = jsonSchemaCount,
            };
        }
        catch (Exception exception)
        {
            RemoveStaging(modelsStaging, warnings);
            RemoveStaging(featuresStaging, warnings);
            if (endpointsStaging is not null)
            {
                RemoveStaging(endpointsStaging, warnings);
            }

            if (jsonSchemaStaging is not null)
            {
                RemoveStaging(jsonSchemaStaging, warnings);
            }

            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Error = $"could not be generated: {exception.Message}",
                LintFindings = lint?.Findings ?? [],
                Patch = patch,
                Warnings = warnings,
                UntypedReferences = untypedReferences,
                BaseUrl = baseUrl ?? string.Empty,
                ModelCount = modelCount,
                OperationCount = operationCount,
                ModelDomainsPolicy = modelDomainsPolicy,
                JsonSchemaDirectory = jsonSchemaDirectory,
            };
        }
    }

    /// <summary>
    /// Writes the files the emit stages answered with. It is the one place a generated file is
    /// opened, which is why no emitter under <c>Emitting</c> or <c>Planning</c> names
    /// <see cref="File"/> or <see cref="Directory"/>.
    /// </summary>
    private static void WriteSources(IEnumerable<GeneratedSource> sources)
    {
        foreach (var source in sources)
        {
            if (Path.GetDirectoryName(source.Path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(
                source.Path,
                source.Text,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    /// <summary>A second failure while cleaning up must not replace the failure being reported.</summary>
    private static void RemoveStaging(string path, List<string> warnings)
    {
        try
        {
            OutputTree.Remove(path);
        }
        catch (Exception exception)
        {
            warnings.Add($"could not delete the staging tree '{path}': {exception.Message}");
        }
    }

    /// <summary>The schema name of every emitted model no rule matches and no root relocates.</summary>
    private static List<string> UnmatchedModelDomains(
        Spec spec,
        ModelDomainPolicy domains,
        ModelDirection direction) =>
        spec.Schemas
            .Where(static schema => !schema.MapsToJsonElement && !schema.IsScalarRoot)
            .Where(schema => direction.Folder(Naming.Pascal(schema.Name)) is null)
            .Where(schema => domains.FallsBack(Naming.Pascal(schema.Name)))
            .Select(static schema => schema.Name)
            .ToList();

    /// <summary>What chose the folders, phrased for the run's <c>policy:</c> line.</summary>
    private static string DescribeModelDomains(ModelDomainPolicy domains, ModelDirection direction)
    {
        var policy = domains.IsFlat ? "flat"
            : domains.FilePath is { } file ? $"{domains.RuleCount} rule(s) in {file}"
            : "prefix";
        return direction.RelocatedModels == 0
            ? policy
            : $"{policy}, {direction.RelocatedModels} root model(s) by direction";
    }

    /// <summary>
    /// Resolves the rule file to write, refusing a directory, the document the run reads and the rule
    /// file it reads: replacing either mid-run would turn an input into the layout it produced.
    /// </summary>
    private static Result<string?, ModelDomainFailure> ValidateModelDomainsOutput(GenerationOptions options)
    {
        var path = options.WriteModelDomains ??
            (options.WriteModelDomainsBeside ? SpecCompanionFile.ModelDomains(options.SpecPath) : null);
        if (path is null)
        {
            return Result<string?, ModelDomainFailure>.Ok(null);
        }

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception exception)
            when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Result<string?, ModelDomainFailure>.Fail(
                new ModelDomainFailure.UnusableOutput(path, exception.Message));
        }

        if (Directory.Exists(full))
        {
            return Result<string?, ModelDomainFailure>.Fail(new ModelDomainFailure.OutputIsDirectory(path));
        }

        if (SameFile(options.SpecPath, full))
        {
            return Result<string?, ModelDomainFailure>.Fail(new ModelDomainFailure.OutputIsDocument(path));
        }

        if (options.ModelDomains is { } policy && File.Exists(policy) && SameFile(policy, full))
        {
            return Result<string?, ModelDomainFailure>.Fail(new ModelDomainFailure.OutputIsRuleFile(path));
        }

        return Result<string?, ModelDomainFailure>.Ok(full);
    }

    private static bool SameFile(string left, string right) =>
        Path.GetFullPath(left).Equals(
            Path.GetFullPath(right),
            OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);

    /// <summary>True when one path holds the other, or they are the same, so a swap of one hits the other.</summary>
    private static bool Overlaps(string left, string right)
    {
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var one = Path.TrimEndingDirectorySeparator(Path.GetFullPath(left));
        var two = Path.TrimEndingDirectorySeparator(Path.GetFullPath(right));
        return one.Equals(two, comparison) ||
            one.StartsWith(two + Path.DirectorySeparatorChar, comparison) ||
            two.StartsWith(one + Path.DirectorySeparatorChar, comparison);
    }

    /// <summary>Checks a document against the official schema without writing anything.</summary>
    public static SpecValidationResult Validate(string specPath)
    {
        JsonObject document;
        try
        {
            var loaded = SpecDocument.Load(specPath);
            if (loaded.Failed)
            {
                return new SpecValidationResult { Error = loaded.Failure!.Message };
            }

            document = loaded.Value;
        }
        catch (Exception exception)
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