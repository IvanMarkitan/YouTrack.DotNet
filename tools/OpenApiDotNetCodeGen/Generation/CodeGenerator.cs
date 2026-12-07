using System.Diagnostics;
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
    /// <summary>
    /// Runs the five named stages as one pipeline — <c>ReadSpec</c>, <c>Validate</c>, <c>Plan</c>,
    /// <c>Parse</c> and <c>Emit</c>, each a function of the run the one before it answered — and then
    /// lets the shell write, swap, record and scaffold what they produced. A stage that stops the run
    /// answers a <see cref="GenerationStop"/> carrying the run as far as it got, so the failure still
    /// reports what had been found by then.
    /// </summary>
    public static GenerationResult Generate(GenerationOptions options)
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        // A run with neither a path nor the text names no document, which is a value the caller can
        // present rather than a defect, so it is answered as a failure naming the argument instead of
        // thrown — and answered before a stage reads it against the working folder.
        var run = GenerationRun.Start(options);
        var outcome = DocumentNamed(options)
            ? ReadSpec(run)
                .Bind(Validate)
                .Bind(Plan)
                .Bind(Parse)
                .Bind(Emit)
            : Result<GenerationRun, GenerationStop>.Fail(
                new GenerationStop.Fatal(run, new GenerationFailure.NoDocument()));

        try
        {
            return outcome.Match(options.EmitOnly ? Answered : Complete, Failed);
        }
        finally
        {
            // The typed document reads through a snapshot, and the result the shell answers carries
            // nothing of it, so the run's copy is given back once both paths have finished with it.
            (outcome.Succeeded ? outcome.Value : outcome.Failure.Run).Parsed?.Dispose();
        }
    }

    /// <summary>Whether the run was given a document: text in hand, or a path that names one on disk.</summary>
    private static bool DocumentNamed(GenerationOptions options) =>
        options.DocumentText is not null || !string.IsNullOrWhiteSpace(options.SpecPath);

    /// <summary>Reads the document from disk; nothing is checked, repaired or planned yet.</summary>
    private static Result<GenerationRun, GenerationStop> ReadSpec(GenerationRun run)
    {
        try
        {
            // A caller that already holds the text — a compiler handing over an additional file — is
            // read from memory, so the run never opens the document it was given.
            var loaded = run.Options.DocumentText is { } text
                ? SpecDocument.TryParse(text)
                : SpecDocument.Load(run.Options.SpecPath);
            return loaded.Succeeded
                ? Ok(run with
                {
                    Document = loaded.Value,
                    SchemaVersion = SpecDocument.Dialect(loaded.Value),
                })
                : Fatal(run, loaded.Failure);
        }
        catch (Exception exception)
        {
            return Fatal(run, new CodeGenFailure.Unhandled(exception.Message));
        }
    }

    /// <summary>
    /// Checks the document the user wrote against the official schema, when the caller asked for it.
    /// It runs before the references are imported and before the repair pass, so what it reports is
    /// the document as it arrived.
    /// </summary>
    private static Result<GenerationRun, GenerationStop> Validate(GenerationRun run)
    {
        if (!run.Options.ValidateAgainstOfficialSchema)
        {
            return Ok(run);
        }

#if NETSTANDARD2_0
        // The check reads the official schema through JsonSchema.Net, which targets the NET
        // runtimes only, so the analyzer-facing build parses and emits without it.
        return Ok(run);
#else
        var findings = SpecSchemaValidator.Validate(run.Document!);
        var checkedRun = run with { SchemaChecked = true, SchemaFindings = findings };
        return findings.Count > 0
            ? Result<GenerationRun, GenerationStop>.Fail(new GenerationStop.SchemaInvalid(checkedRun))
            : Ok(checkedRun);
#endif
    }

    /// <summary>
    /// Imports the components another file holds, resolves the run's names, and decides the rule file,
    /// the folder layout and the lint's verdict — everything a run must settle before it may write.
    /// A lint error stops the run here, so the repair pass never sees a document it refused.
    /// </summary>
    private static Result<GenerationRun, GenerationStop> Plan(GenerationRun run)
    {
        var options = run.Options;

        // After the schema check, which reads the document the user wrote: a reference to another
        // file or URL is imported so the lint and the loader read the whole of a split document.
        var resolved = SpecReferences.Resolve(
            run.Document!,
            options.SpecPath,
            options.RemoteDocuments ?? RemoteDocument.Fetch);
        if (resolved.Failed)
        {
            return Fatal(run, resolved.Failure);
        }

        var document = resolved.Value;

        SpecNames identity;
        try
        {
            identity = SpecIdentity.Resolve(options, document);
        }
        catch (InvalidOperationException exception)
        {
            return Fatal(run, new CodeGenFailure.Unhandled(exception.Message));
        }

        var policy = ModelDomainPolicy.For(
            options.ModelDomains,
            options.FallbackModelDomain,
            options.SpecPath);
        if (policy.Failed)
        {
            return Fatal(run, policy.Failure);
        }

        var ruleFile = ValidateModelDomainsOutput(options);
        if (ruleFile.Failed)
        {
            return Fatal(run, ruleFile.Failure);
        }

        var layout = LayoutOf(options, identity);
        if (layout.Failed)
        {
            return Fatal(run, layout.Failure);
        }

        // A document without a server still gets a base URL to report and to generate against: the
        // caller's value, or a reserved example.com host named after the service.
        var fallbackBaseUrl =
            options.FallbackBaseUrl ?? SpecIdentity.PlaceholderBaseUrl(identity.ServiceName);

        var lint = SpecLint.Analyze(document, fix: true, fallbackBaseUrl);
        var linted = run with { Document = document, Lint = lint };
        if (lint.ErrorCount > 0)
        {
            return Result<GenerationRun, GenerationStop>.Fail(new GenerationStop.LintErrors(linted));
        }

        return Ok(linted with
        {
            Plan = new GenerationPlan(
                identity,
                policy.Value,
                ruleFile.Value,
                fallbackBaseUrl,
                layout.Value),
        });
    }

    /// <summary>
    /// Repairs the document, loads it as typed values and decides what the repair found. The roots,
    /// the counts and the policy line are all read before anything is written, so a run that stops
    /// here leaves the previous tree in place.
    /// </summary>
    private static Result<GenerationRun, GenerationStop> Parse(GenerationRun run)
    {
        var plan = run.Plan!;
        var document = run.Document!;
        var warnings = new List<string>();
        JsonDocument? snapshot = null;

        try
        {
            var counts = SpecPatcher.Patch(document, warnings);
            var patch = new PatchSummary(
                counts.SecurityFixed,
                counts.CredentialsRemoved,
                counts.DiscriminatorsFixed,
                counts.RefSiblingsWrapped);

            // The snapshot owns the elements the typed document reads through, so the run keeps it
            // alive until the shell has answered; Generate gives it back after that.
            snapshot = JsonDocument.Parse(document.ToJsonString());
            var spec = SpecLoader.Load(snapshot, run.Options.FallbackBaseUrl);

            // The roots decide the folder of the models they name, so they are read before anything
            // is written and before the policy line describes the layout. Both stages report an
            // unresolved reference into one log, so the run lists each one once.
            var untyped = new HashSet<string>(spec.UntypedReferences, StringComparer.Ordinal);
            var direction = ModelDirection.From(spec, untyped);
            var policyLine = run.Options.ModelDomainSelector is null
                ? DescribeModelDomains(plan.Domains, direction)
                : null;

            // The placeholder is only for reporting and for relative routes; a package must not ship it.
            var placeholder = spec.DefaultBaseUrl is null && run.Options.FallbackBaseUrl is null;

            var parsed = run with
            {
                Patch = patch,
                Warnings = [.. run.Warnings, .. warnings],
                Spec = spec,
                Parsed = snapshot,
                Untyped = untyped,
                Direction = direction,
                ModelDomainsPolicy = policyLine,
                BaseUrl = spec.DefaultBaseUrl ?? plan.FallbackBaseUrl,
                ModelCount = spec.Schemas.Count(static schema => schema.WritesClass),
                OperationCount = spec.Operations.Count,
            };

            // A strict run refuses the fallback the warning would report, before anything is written.
            if (run.Options.StrictModelDomains && run.Options.ModelDomainSelector is null &&
                UnmatchedModelDomains(spec, plan.Domains, direction) is { Count: > 0 } unmatched)
            {
                return Fatal(parsed, new GenerationFailure.UnmatchedDomains(
                    unmatched.Count,
                    plan.Domains.Fallback,
                    unmatched));
            }

            // The scaffolded client carries a DefaultBaseUrl constant, so it needs a real URL.
            return run.Options.Scaffold && placeholder
                ? Fatal(parsed, new GenerationFailure.NoBaseUrlForScaffold())
                : Ok(parsed);
        }
        catch (Exception exception)
        {
            snapshot?.Dispose();
            return Fatal(
                run with { Warnings = [.. run.Warnings, .. warnings] },
                new CodeGenFailure.Unhandled(exception.Message));
        }
    }

    /// <summary>
    /// Answers every file the run writes, all of them computed from the parsed document and the plan.
    /// It opens nothing: the swap, the manifest and the scaffold are the shell's, and
    /// <see cref="GeneratedFileWriter"/> is the one place a file is opened at all.
    /// </summary>
    private static Result<GenerationRun, GenerationStop> Emit(GenerationRun run)
    {
        var options = run.Options;
        var plan = run.Plan!;
        var layout = plan.Layout;
        var spec = run.Spec!;

        var built = CodeGenSettings.From(options, plan.Identity, plan.Domains, run.Direction!);
        if (built.Failed)
        {
            return Fatal(run, built.Failure);
        }

        var settings = built.Value;

        try
        {
            var warnings = new List<string>();
            var sources = new List<GeneratedSource>();

            // The plan is what emission reads: the document stays the loader's, and every decision
            // that needs it — the class a reference names, the hoisted defaults, the models' domains
            // — is settled here, before the first file is written.
            var source = DocumentPlan.From(spec, run.Untyped, run.Direction);

            // The failure body the document describes is read once for the whole client, since the
            // runtime carries one ApiError: the settings decide whether the scaffold types it.
            settings = settings with { ProblemType = source.ProblemType() };

            var modelPlan = ModelPlan.From(spec);
            var (modelSources, modelWarnings) =
                ModelEmitter.Emit(source, layout.ModelsStaging, modelPlan, settings);
            sources.AddRange(modelSources);
            warnings.AddRange(modelWarnings);

            var names = OperationNaming.Assign(source.Operations);
            var (parameterSources, parameterRecords) =
                ParameterGroup.Emit(source, layout.ModelsStaging, names, settings);
            sources.AddRange(parameterSources);

            // A response's declared headers are read as the types their schemas name, in a record
            // beside the response models; the caller reads it from the envelope the method answers.
            var (headerSources, headerRecords) = ResponseHeaders.Emit(
                new ResponseHeadersRequest(source, layout.ModelsStaging, names, settings));
            sources.AddRange(headerSources);

            // A callback is a route the server delivers to, so its operation names no method but a
            // class of constants and the receiver a host implements to answer that route.
            var (callbackSources, callbackClasses, callbackDeliveries) = CallbackRoutes.Emit(
                new CallbackRoutesRequest(source, layout.ModelsStaging, names, settings));
            sources.AddRange(callbackSources);

            // A link is a follow-up call read from a response, so it names a method rather than a
            // payload: a class of constants beside the response models says where each one leads.
            var (linkSources, linkClasses) = LinkRoutes.Emit(
                new LinkRoutesRequest(source, layout.ModelsStaging, names, settings));
            sources.AddRange(linkSources);

            // A webhook is delivered by the server rather than called by the client, so its
            // operation names no method: a receiver interface beside the request models says what
            // a host reads when it fires.
            var (webhookSources, webhookReceivers) = WebhookReceivers.Emit(
                new WebhookReceiversRequest(source, layout.ModelsStaging, settings));
            sources.AddRange(webhookSources);

            var jsonSchemaCount = 0;
            if (layout.JsonSchemaStaging is not null)
            {
                var schemaSources = new JsonSchemaEmitter(source, layout.JsonSchemaStaging, warnings, settings).Emit();
                jsonSchemaCount = schemaSources.Count;
                sources.AddRange(schemaSources);
            }

            sources.AddRange(
                new ApiSurfaceEmitter(layout.SurfaceStaging, settings, namesClient: layout.ApiDirectory is null).Emit());
            sources.AddRange(new ApiEndpointsEmitter(source, layout.SurfaceStaging, settings).Emit());
            var security = SecurityPlan.For(spec, warnings);
            var client = new ClientEmitter(source, layout.FeaturesStaging, names, settings, security);
            sources.AddRange(client.Emit());
            sources.AddRange(new InterfaceEmitter(source, layout.SurfaceStaging, names, settings).Emit());

            // A union whose members share no discriminated base is carried by one type of the
            // document's own. Every position has been typed by now, so the carrier knows whether the
            // document declared one and under which name; a document with none writes no file.
            if (source.Unions.Named)
            {
                sources.Add(UnionValueEmitter.Emit(layout.ModelsStaging, settings, source.Unions.Name));
            }

            // A root that declares no class of its own is carried by a type named after it, written
            // only when a reference to the root named it. The client and the endpoints type the
            // bodies and responses they pass to the serializer, so the roots they note are written
            // here, once every position has been typed.
            sources.AddRange(ModelEmitter.ScalarRootSources(source, layout.ModelsStaging, settings));

            // The client resolves its serializer metadata from a context the tree carries, so every
            // type it can read or write is named there: the models the document declares and the
            // bodies, parts and responses its operations pass to the serializer. A caller that
            // places the text in a compilation gets no context: Roslyn generators never see another
            // generator's output, so System.Text.Json could not complete the partial a second time.
            if (!options.EmitOnly)
            {
                sources.Add(JsonContextEmitter.Emit(
                    layout.FeaturesStaging,
                    settings,
                    source.Schemas
                        .Where(static schema => schema.WritesClass)
                        .Select(schema => settings.Contract(schema.TypeName))
                        .Concat(source.Unions.Named ? [settings.Contract(source.Unions.Name)] : [])
                        .Concat(source.ScalarRoots.Written.Select(root => settings.Contract(root.TypeName)))
                        .Concat(source.Shapes.RequestTypes.Select(settings.Contract))
                        .Concat(client.SerializedTypes)));
            }

            // The hoisted parameter defaults are one type shared by every slice, so they live in a
            // file of their own. A split run keeps a copy in each project that names them.
            var parameterDefaults = source.Defaults.Declarations;
            sources.AddRange(ParameterDefaults.Emit(layout.FeaturesStaging, settings, parameterDefaults));
            if (!string.Equals(layout.SurfaceStaging, layout.FeaturesStaging, StringComparison.OrdinalIgnoreCase))
            {
                sources.AddRange(ParameterDefaults.Emit(layout.SurfaceStaging, settings, parameterDefaults));
            }

            return Ok(run with
            {
                Settings = settings,
                Security = security,
                Sources = sources,
                Warnings = [.. run.Warnings, .. warnings],
                GeneratedRecords =
                [
                    .. parameterRecords,
                    .. headerRecords,
                    .. callbackClasses,
                    .. linkClasses,
                    .. callbackDeliveries.Select(static delivery => delivery.Interface),
                    .. webhookReceivers.Select(static receiver => receiver.Interface),
                ],
                Receivers = [.. callbackDeliveries, .. webhookReceivers],
                JsonSchemaCount = jsonSchemaCount,
                UntypedReferences = source.Untyped.Order(StringComparer.Ordinal).ToList(),
            });
        }
        catch (Exception exception)
        {
            return Fatal(run, new CodeGenFailure.Unhandled(exception.Message));
        }
    }

    /// <summary>
    /// Generates a document the caller already holds, answering every file as text and writing
    /// nothing. It is the whole run in emit-only mode: <paramref name="options"/> names the document
    /// and the root its folders sit under, and carries whatever the caller decided for the names,
    /// the base URL and the model folders.
    /// </summary>
    public static GenerationResult GenerateText(GenerationOptions options, string text)
    {
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (text is null)
        {
            throw new ArgumentNullException(nameof(text));
        }

        return Generate(options with { DocumentText = text, EmitOnly = true });
    }

    /// <summary>
    /// The same emit-only run, built from plain values. It is the entry point a caller compiled for
    /// <c>netstandard2.0</c> uses — a Roslyn generator, say — because an <c>init</c> setter this
    /// assembly states cannot be called from one: the polyfilled <c>IsExternalInit</c> a
    /// <c>netstandard2.0</c> caller sees is a different type from the framework's, so the setter a
    /// host loads is not the one such a caller compiled against. The values arrive as one record, so
    /// the caller names the field it fills instead of counting positions.
    /// </summary>
    public static GenerationResult GenerateText(TextGenerationRequest request)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        return GenerateText(
            new GenerationOptions
            {
                SpecPath = request.Path,
                SdkDirectory = request.RootDirectory,
                Namespace = request.ClientNamespace,
                ContractsNamespace = request.ContractsNamespace,
                ClientClassName = request.ClientName,
                FallbackBaseUrl = request.BaseUrl,
                ModelDomains = request.ModelDomains,
            },
            request.Text);
    }

    /// <summary>
    /// The shell: stages what the emitters answered, swaps it in, records it in the manifest,
    /// scaffolds the project pair and answers the whole file set as text. It is the only place the
    /// run touches the disk, and every write goes through <see cref="GeneratedFileWriter"/>, so a
    /// failure here leaves the previous tree in place and is reported as a swap failure.
    /// </summary>
    private static GenerationResult Complete(GenerationRun run)
    {
        var options = run.Options;
        var plan = run.Plan!;
        var layout = plan.Layout;
        var settings = run.Settings!;
        var warnings = run.Warnings.ToList();

        try
        {
            OutputTree.Remove(layout.ModelsStaging);
            OutputTree.Remove(layout.FeaturesStaging);
            if (layout.EndpointsStaging is not null)
            {
                OutputTree.Remove(layout.EndpointsStaging);
            }

            if (layout.JsonSchemaStaging is not null)
            {
                OutputTree.Remove(layout.JsonSchemaStaging);
            }

            OutputTree.Remove(Path.Combine(layout.SdkDirectory, "Generated"));

            GeneratedFileWriter.Write(run.Sources);

            // Read from the staged tree, so the rule file and the folder counts only ever describe a
            // layout that then replaces the target: a failed write leaves the previous tree in place.
            // A record the emitters wrote for one operation is not a schema, so no rule file names it
            // and no folder count of the document's models includes it.
            var emitted = ModelDomainFile.Read(layout.ModelsStaging, settings.FileSuffix);
            if (run.GeneratedRecords.Count > 0)
            {
                emitted = emitted
                    .Where(model => !run.GeneratedRecords.Contains(model.Type, StringComparer.Ordinal))
                    .ToList();
            }

            var modelDomainRuleCount = plan.RuleFile switch
            {
                null => 0,
                _ when options.CompactModelDomains => ModelDomainFile.WriteCompact(plan.RuleFile, emitted),
                _ => ModelDomainFile.Write(plan.RuleFile, emitted),
            };

            var folders = emitted
                .GroupBy(static model => model.Folder, StringComparer.Ordinal)
                .OrderByDescending(static group => group.Count())
                .ThenBy(static group => group.Key, StringComparer.Ordinal)
                .ToList();
            var largest = folders.FirstOrDefault();

            var swaps = SwapsOf(layout);

            var kept = OutputTree.ReplaceAll([.. swaps]);
            warnings.AddRange(kept.Select(path => $"the previous tree is kept at '{path}'"));

            // What the swapped trees hold now: the record covers them, so a tree a later run stops
            // writing (a dropped --json-schema, say) can be pruned file by file.
            var generated = new List<string>();
            foreach (var tree in new[] { layout.ModelsDirectory, layout.FeaturesDirectory, layout.EndpointsDirectory })
            {
                if (tree is not null)
                {
                    generated.AddRange(Directory.EnumerateFiles(tree, "*", SearchOption.AllDirectories));
                }
            }

            if (layout.JsonSchemaDirectory is not null)
            {
                generated.AddRange(
                    Directory.EnumerateFiles(layout.JsonSchemaDirectory, "*", SearchOption.AllDirectories));
            }

            var scaffolded = new List<string>();
            var scaffoldOutgoing = new List<GeneratedSource>();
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
                    new(
                        settings,
                        options,
                        layout.SdkDirectory,
                        layout.ApiDirectory,
                        layout.ContractsDirectory,
                        layout.ConsumerDirectory,
                        run.BaseUrl,
                        License: SpecLicense.Expression(run.Document),
                        Contact: SpecContact.Read(run.Document),
                        ExternalDocs: SpecExternalDocs.Url(run.Document),
                        SolutionName: layout.SolutionName,
                        Security: run.Security,
                        Receivers: run.Receivers),
                    new(
                        scaffoldOutgoing,
                        keptScaffold,
                        scaffoldProduced,
                        scaffoldOwned,
                        warnings));

                // The scaffold writes each project file through the same adapter as the sources and hands
                // it back too, so the run can answer the whole set it laid down.
                scaffolded.AddRange(scaffoldOutgoing.Select(static file => file.Path));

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
                SchemaChecked = run.SchemaChecked,
                SchemaVersion = run.SchemaVersion,
                LintFindings = run.LintFindings,
                Patch = run.Patch,
                Warnings = warnings,
                UntypedReferences = run.UntypedReferences,
                Files = [.. run.Sources.Select(source => At(source, swaps)), .. scaffoldOutgoing],
                ScaffoldedFiles = scaffolded,
                KeptScaffoldFiles = keptScaffold,
                RemovedScaffoldFiles = removedScaffold,
                RemovedGeneratedFiles = removedGenerated,
                OutputManifestFile = manifestFile,
                SolutionFile = solutionFile,
                BaseUrl = run.BaseUrl,
                ModelCount = run.ModelCount,
                OperationCount = run.OperationCount,
                ContractsDirectory = layout.ContractsDirectory,
                SdkDirectory = layout.SdkDirectory,
                ApiDirectory = layout.ApiDirectory,
                ConsumerDirectory = layout.ConsumerDirectory,
                ModelDomainsFile = plan.RuleFile,
                ModelDomainRuleCount = modelDomainRuleCount,
                ModelDomainsPolicy = run.ModelDomainsPolicy,
                ModelFolderCount = folders.Count,
                SingleModelFolderCount = folders.Count(static group => group.Count() == 1),
                LargestModelFolder = largest?.Key,
                LargestModelFolderCount = largest?.Count() ?? 0,
                JsonSchemaDirectory = layout.JsonSchemaDirectory,
                JsonSchemaCount = run.JsonSchemaCount,
            };
        }
        catch (Exception exception)
        {
            RemoveStaging(layout.ModelsStaging, warnings);
            RemoveStaging(layout.FeaturesStaging, warnings);
            if (layout.EndpointsStaging is not null)
            {
                RemoveStaging(layout.EndpointsStaging, warnings);
            }

            if (layout.JsonSchemaStaging is not null)
            {
                RemoveStaging(layout.JsonSchemaStaging, warnings);
            }

            return new GenerationResult
            {
                Status = GenerationStatus.Failed,
                Failure = new GenerationFailure.SwapFailed(exception.Message),
                SchemaChecked = run.SchemaChecked,
                SchemaVersion = run.SchemaVersion,
                LintFindings = run.LintFindings,
                Patch = run.Patch,
                Warnings = warnings,
                UntypedReferences = run.UntypedReferences,
                BaseUrl = run.BaseUrl,
                ModelCount = run.ModelCount,
                OperationCount = run.OperationCount,
                ModelDomainsPolicy = run.ModelDomainsPolicy,
                JsonSchemaDirectory = layout.JsonSchemaDirectory,
            };
        }
    }

    /// <summary>
    /// The emit-only shell: it answers the stages' file set at the paths a written run would have
    /// swapped it in at, beside the hand-written runtime, and touches nothing. The manifest, the
    /// rule file and the project files are a written run's business, so none of them runs here.
    /// </summary>
    private static GenerationResult Answered(GenerationRun run)
    {
        var plan = run.Plan!;
        var layout = plan.Layout;
        var settings = run.Settings!;
        var swaps = SwapsOf(layout);

        var runtime = ProjectScaffolder.RenderRuntime(
            new(
                settings,
                run.Options,
                layout.SdkDirectory,
                layout.ApiDirectory,
                layout.ContractsDirectory,
                ConsumerDirectory: null,
                run.BaseUrl,
                License: SpecLicense.Expression(run.Document),
                Contact: SpecContact.Read(run.Document),
                ExternalDocs: SpecExternalDocs.Url(run.Document),
                SolutionName: layout.SolutionName,
                Security: run.Security,
                Receivers: run.Receivers));

        return new GenerationResult
        {
            Status = GenerationStatus.Succeeded,
            SchemaChecked = run.SchemaChecked,
            SchemaVersion = run.SchemaVersion,
            LintFindings = run.LintFindings,
            Patch = run.Patch,
            Warnings = run.Warnings,
            UntypedReferences = run.UntypedReferences,
            Files = [.. run.Sources.Select(source => At(source, swaps)), .. runtime],
            BaseUrl = run.BaseUrl,
            ModelCount = run.ModelCount,
            OperationCount = run.OperationCount,
            ContractsDirectory = layout.ContractsDirectory,
            SdkDirectory = layout.SdkDirectory,
            ApiDirectory = layout.ApiDirectory,
            ModelDomainsFile = plan.RuleFile,
            ModelDomainsPolicy = run.ModelDomainsPolicy,
        };
    }

    /// <summary>The staging tree each target replaces: what a file's path becomes once the run is done.</summary>
    private static List<(string Staging, string Target)> SwapsOf(GenerationLayout layout)
    {
        var swaps = new List<(string Staging, string Target)>
        {
            (layout.ModelsStaging, layout.ModelsDirectory),
            (layout.FeaturesStaging, layout.FeaturesDirectory),
        };

        if (layout.EndpointsStaging is not null && layout.EndpointsDirectory is not null)
        {
            swaps.Add((layout.EndpointsStaging, layout.EndpointsDirectory));
        }

        if (layout.JsonSchemaStaging is not null && layout.JsonSchemaDirectory is not null)
        {
            swaps.Add((layout.JsonSchemaStaging, layout.JsonSchemaDirectory));
        }

        return swaps;
    }

    /// <summary>The failure the caller gets, read from the stop's one case and the run it carries.</summary>
    private static GenerationResult Failed(GenerationStop stop)
    {
        var run = stop.Run;
        var report = new GenerationResult
        {
            Status = GenerationStatus.Failed,
            SchemaChecked = run.SchemaChecked,
            SchemaVersion = run.SchemaVersion,
            LintFindings = run.LintFindings,
            Patch = run.Patch,
            Warnings = run.Warnings,
            UntypedReferences = run.UntypedReferences,
            BaseUrl = run.BaseUrl,
            ModelCount = run.ModelCount,
            OperationCount = run.OperationCount,
            ModelDomainsPolicy = run.ModelDomainsPolicy,
            JsonSchemaDirectory = run.Plan?.Layout.JsonSchemaDirectory,
        };

        return stop switch
        {
            GenerationStop.SchemaInvalid => report with
            {
                Status = GenerationStatus.SchemaInvalid,
                SchemaFindings = run.SchemaFindings,
                SchemaVersion = run.SchemaVersion ?? "unknown",
            },
            GenerationStop.LintErrors => report with { Status = GenerationStatus.LintFailed },
            GenerationStop.Fatal fatal => report with { Failure = fatal.Failure },
            _ => throw new UnreachableException($"No failure arm for {stop.GetType().Name}."),
        };
    }

    private static Result<GenerationRun, GenerationStop> Ok(GenerationRun run) =>
        Result<GenerationRun, GenerationStop>.Ok(run);

    private static Result<GenerationRun, GenerationStop> Fatal(
        GenerationRun run,
        CodeGenFailure failure) =>
        Result<GenerationRun, GenerationStop>.Fail(new GenerationStop.Fatal(run, failure));

    /// <summary>
    /// Resolves every folder a run uses, refusing a JSON Schema destination that holds, or sits
    /// inside, a tree the run swaps. It is a function of the options and the document's identity.
    /// </summary>
    private static Result<GenerationLayout, CodeGenFailure> LayoutOf(
        GenerationOptions options,
        SpecNames identity)
    {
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
                // An emit-only run answers every file from one root, because a caller naming each
                // source — a generator adding hints to a compilation — needs a path relative to the
                // folder it treats as the tree, not a sibling contracts folder it never created.
                contractsDirectory = Path.GetFullPath(
                    options.ContractsDirectory
                        ?? (options.EmitOnly
                            ? options.SdkDirectory
                            : Path.Combine(options.SdkDirectory, "..", identity.ContractsNamespace)));
            }
        }
        catch (ArgumentException exception)
        {
            return Result<GenerationLayout, CodeGenFailure>.Fail(
                new CodeGenFailure.Unhandled(exception.Message));
        }

        var modelsDirectory = Path.Combine(contractsDirectory, TreeFolders.Models);
        var featuresDirectory = Path.Combine(sdkDirectory, TreeFolders.Features);
        var endpointsDirectory = apiDirectory is null
            ? null
            : Path.Combine(apiDirectory, TreeFolders.Features);

        string? jsonSchemaDirectory = null;
        if (options.JsonSchemaDirectory is { } jsonSchema)
        {
            try
            {
                jsonSchemaDirectory = Path.GetFullPath(jsonSchema);
            }
            catch (Exception exception)
                when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return Result<GenerationLayout, CodeGenFailure>.Fail(
                    new GenerationFailure.UnusablePath(jsonSchema, exception.Message));
            }

            // A destination that holds, or sits inside, a tree the run swaps would be deleted by
            // that swap, so the two can never name the same folder.
            foreach (var tree in new[] { modelsDirectory, featuresDirectory, endpointsDirectory })
            {
                if (tree is not null && Overlaps(jsonSchemaDirectory, tree))
                {
                    return Result<GenerationLayout, CodeGenFailure>.Fail(
                        new GenerationFailure.OverlappingFolder(jsonSchema, tree));
                }
            }
        }

        return Result<GenerationLayout, CodeGenFailure>.Ok(new GenerationLayout(
            sdkDirectory,
            contractsDirectory,
            apiDirectory,
            consumerDirectory,
            solutionName,
            modelsDirectory,
            featuresDirectory,
            endpointsDirectory,
            modelsDirectory + ".tmp",
            featuresDirectory + ".tmp",
            endpointsDirectory is null ? null : endpointsDirectory + ".tmp",
            jsonSchemaDirectory,
            jsonSchemaDirectory is null ? null : jsonSchemaDirectory + ".tmp"));
    }

    /// <summary>
    /// One answered file at the path it occupies once the run is done: a source is written into a
    /// staging tree that the swap renames, so the answer names the tree that replaced it rather than
    /// the scratch folder it was written through.
    /// </summary>
    private static GeneratedSource At(
        GeneratedSource source,
        IReadOnlyList<(string Staging, string Target)> swaps)
    {
        foreach (var (staging, target) in swaps)
        {
            if (source.Path.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return source with { Path = target + source.Path[staging.Length..] };
            }
        }

        return source;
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
            .Where(static schema => schema.WritesClass)
            .Where(schema => direction.Folder(schema.TypeName) is null)
            .Where(schema => domains.FallsBack(schema.TypeName))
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
            Framework.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);

    /// <summary>True when one path holds the other, or they are the same, so a swap of one hits the other.</summary>
    private static bool Overlaps(string left, string right)
    {
        var comparison = Framework.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var one = Framework.TrimEndingDirectorySeparator(Path.GetFullPath(left));
        var two = Framework.TrimEndingDirectorySeparator(Path.GetFullPath(right));
        return one.Equals(two, comparison) ||
            one.StartsWith(two + Path.DirectorySeparatorChar, comparison) ||
            two.StartsWith(one + Path.DirectorySeparatorChar, comparison);
    }

    /// <summary>Checks a document against the official schema without writing anything.</summary>
#if NET10_0_OR_GREATER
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
#endif
}
