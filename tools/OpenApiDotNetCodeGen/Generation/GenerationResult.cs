namespace OpenApiDotNetCodeGen;

public enum GenerationStatus
{
    Succeeded,
    SchemaInvalid,
    LintFailed,
    Failed,
}

/// <summary>What was repaired before emission; all zero when the document needed no patching.</summary>
public sealed record PatchSummary(
    int SecurityFixed,
    int CredentialsRemoved,
    int DiscriminatorsFixed,
    int RefSiblingsWrapped)
{
    public bool HasChanges => this != new PatchSummary(0, 0, 0, 0);
}

/// <summary>
/// The outcome of one run. The CLI prints these findings; the library never writes to the console.
/// </summary>
public sealed record GenerationResult
{
    public required GenerationStatus Status { get; init; }

    /// <summary>
    /// The failure that stopped the run, or null when nothing did; the CLI spells the <c>error:</c>
    /// line and the exit code from it.
    /// </summary>
    public CodeGenFailure? Failure { get; init; }

    public bool SchemaChecked { get; init; }

    public string? SchemaVersion { get; init; }

    public IReadOnlyList<SchemaFinding> SchemaFindings { get; init; } = [];

    public IReadOnlyList<LintFinding> LintFindings { get; init; } = [];

    public PatchSummary Patch { get; init; } = new(0, 0, 0, 0);

    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>References that named no component schema and became <c>JsonElement</c>.</summary>
    public IReadOnlyList<string> UntypedReferences { get; init; } = [];

    /// <summary>
    /// Every file the run wrote, with the exact text it wrote there and the path the file ended up
    /// at: the emitted models, features, interface and endpoint files, the JSON Schema tree when one
    /// was asked for, and — when the run scaffolded — the project files, the solution and the
    /// hand-written runtime. The manifest and the model-domain rule file are bookkeeping the run
    /// keeps for itself and are not part of it. A caller can place this set itself instead of letting
    /// the run write it.
    /// </summary>
    public IReadOnlyList<GeneratedSource> Files { get; init; } = [];

    /// <summary>Project and runtime files the scaffold pass wrote; empty without <c>--scaffold</c>.</summary>
    public IReadOnlyList<string> ScaffoldedFiles { get; init; } = [];

    /// <summary>Scaffold files that already existed and were left untouched.</summary>
    public IReadOnlyList<string> KeptScaffoldFiles { get; init; } = [];

    /// <summary>
    /// Stale scaffold files the run deleted because it no longer writes them and they were unchanged
    /// since the previous run recorded them; empty without <c>--clean</c>.
    /// </summary>
    public IReadOnlyList<string> RemovedScaffoldFiles { get; init; } = [];

    /// <summary>
    /// Stale generated files the run deleted for the same reason — a json-schema tree a later run no
    /// longer asks for, say; empty without <c>--clean</c>.
    /// </summary>
    public IReadOnlyList<string> RemovedGeneratedFiles { get; init; } = [];

    /// <summary>
    /// The manifest the run read and rewrote beside its solution, or null without a scaffold.
    /// </summary>
    public string? OutputManifestFile { get; init; }

    /// <summary>
    /// The absolute solution file the scaffold pass wrote or kept, listing the projects it laid out;
    /// null without <c>--scaffold</c>.
    /// </summary>
    public string? SolutionFile { get; init; }

    public string BaseUrl { get; init; } = string.Empty;

    /// <summary>
    /// The absolute contracts folder the run used; a caller that passed no
    /// <see cref="GenerationOptions.ContractsDirectory"/> learns the derived path here.
    /// </summary>
    public string ContractsDirectory { get; init; } = string.Empty;

    /// <summary>The absolute SDK folder the run used; a split run nests it under the root.</summary>
    public string SdkDirectory { get; init; } = string.Empty;

    /// <summary>
    /// The absolute Api folder a split run wrote, or null for the two-tree layout; the interfaces,
    /// endpoint constants and shared surface live under its <c>Features</c> folder.
    /// </summary>
    public string? ApiDirectory { get; init; }

    /// <summary>
    /// The console consumer a split run scaffolds, or null when no scaffold ran or the layout is the
    /// two-tree one; it references the Sdk project and is never regenerated.
    /// </summary>
    public string? ConsumerDirectory { get; init; }

    /// <summary>
    /// Model classes the run emits, or had staged when the swap failed; a union schema that maps to
    /// <c>JsonElement</c> emits none.
    /// </summary>
    public int ModelCount { get; init; }

    public int OperationCount { get; init; }

    /// <summary>
    /// The absolute rule file the run wrote, or null when none was asked for; its rules reproduce
    /// the folders the run emitted.
    /// </summary>
    public string? ModelDomainsFile { get; init; }

    /// <summary>The exact rules in <see cref="ModelDomainsFile"/>; zero when there is no file.</summary>
    public int ModelDomainRuleCount { get; init; }

    /// <summary>
    /// What chose the model folders: <c>prefix</c>, <c>flat</c>, or
    /// <c>&lt;n&gt; rule(s) in &lt;path&gt;</c>; null when the caller supplied a model-domain selector.
    /// </summary>
    public string? ModelDomainsPolicy { get; init; }

    /// <summary>The distinct model folders the run emitted.</summary>
    public int ModelFolderCount { get; init; }

    /// <summary>How many of <see cref="ModelFolderCount"/> hold exactly one model.</summary>
    public int SingleModelFolderCount { get; init; }

    /// <summary>The folder holding the most models, or null when the run emitted none.</summary>
    public string? LargestModelFolder { get; init; }

    /// <summary>The models in <see cref="LargestModelFolder"/>; the first folder by name on a tie.</summary>
    public int LargestModelFolderCount { get; init; }

    /// <summary>
    /// The tree of draft 2020-12 JSON Schema files the run wrote, or null when none was asked for;
    /// it holds one file per component schema, in the folder the model tree used.
    /// </summary>
    public string? JsonSchemaDirectory { get; init; }

    /// <summary>The schema files in <see cref="JsonSchemaDirectory"/>.</summary>
    public int JsonSchemaCount { get; init; }

    public bool Succeeded => Status == GenerationStatus.Succeeded;
}