using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// One run as it stands after the stage that last answered: the request it was started with, the
/// document as far as it has been read and repaired, and everything the caller will be told. A stage
/// answers a new value rather than changing this one, so what it reads is the whole of its input.
/// </summary>
internal sealed record GenerationRun
{
    /// <summary>The request the run was started with; every stage reads it and none changes it.</summary>
    public required GenerationOptions Options { get; init; }

    /// <summary>The document being generated from, once it has been read.</summary>
    public JsonObject? Document { get; init; }

    /// <summary>True once the official-schema check has run, whether or not it found anything.</summary>
    public bool SchemaChecked { get; init; }

    /// <summary>The OpenAPI version the document declares, or null when it declares none.</summary>
    public string? SchemaVersion { get; init; }

    /// <summary>What the official-schema check found; empty when it was not asked for.</summary>
    public IReadOnlyList<SchemaFinding> SchemaFindings { get; init; } = [];

    /// <summary>What the lint found, or null before it has run.</summary>
    public LintReport? Lint { get; init; }

    /// <summary>What the repair pass changed; zero when it changed nothing.</summary>
    public PatchSummary Patch { get; init; } = new(0, 0, 0, 0);

    /// <summary>What the stages want the caller to read; the shell adds the tree and scaffold notes.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>References that named no component schema and became <c>JsonElement</c>.</summary>
    public IReadOnlyList<string> UntypedReferences { get; init; } = [];

    /// <summary>
    /// The log a stage writes an unresolved reference into while it types a position, seeded with the
    /// ones the load met. The stages share it so the run reports each reference once.
    /// </summary>
    public ISet<string> Untyped { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The base URL the document or the fallback chose; empty before the document is parsed.</summary>
    public string BaseUrl { get; init; } = string.Empty;

    /// <summary>Model classes the document asks for; zero before it has been parsed.</summary>
    public int ModelCount { get; init; }

    /// <summary>Operations the document declares; zero before it has been parsed.</summary>
    public int OperationCount { get; init; }

    /// <summary>What chose the model folders, phrased for the run's <c>policy:</c> line.</summary>
    public string? ModelDomainsPolicy { get; init; }

    /// <summary>Where the run writes and what it decided before writing; null until planned.</summary>
    public GenerationPlan? Plan { get; init; }

    /// <summary>The direction each operation root uses a model in; null until parsed.</summary>
    public ModelDirection? Direction { get; init; }

    /// <summary>The names the emitters write; null until emitted.</summary>
    public CodeGenSettings? Settings { get; init; }

    /// <summary>
    /// The credentials the emitted client carries; null until emitted. The shell reads it for the
    /// scaffold, whose registration is the only place a client certificate can be held.
    /// </summary>
    public SecurityPlan? Security { get; init; }

    /// <summary>The typed document the emitters read; null until parsed.</summary>
    public Spec? Spec { get; init; }

    /// <summary>
    /// The parsed snapshot <see cref="Spec"/> reads through, which its elements point into: the run
    /// owns it until the shell has built the result, and <c>Generate</c> disposes it there.
    /// </summary>
    public JsonDocument? Parsed { get; init; }

    /// <summary>
    /// The records the emitters write beside the models for one operation — its parameter group and
    /// its response headers — which are no schema of the document, so no rule file names them.
    /// </summary>
    public IReadOnlyList<string> GeneratedRecords { get; init; } = [];

    /// <summary>
    /// The deliveries the document declares, each with the webhook name or the callback route it
    /// serves, so the scaffold can register the interfaces a host implements; empty until emitted.
    /// </summary>
    public IReadOnlyList<Delivery> Receivers { get; init; } = [];

    /// <summary>Every file the emit stages answered with, waiting for the shell to write it.</summary>
    public IReadOnlyList<GeneratedSource> Sources { get; init; } = [];

    /// <summary>The JSON Schema files among <see cref="Sources"/>.</summary>
    public int JsonSchemaCount { get; init; }

    /// <summary>What the lint reported, in the shape <see cref="GenerationResult"/> asks for.</summary>
    public IReadOnlyList<LintFinding> LintFindings => Lint?.Findings ?? [];

    /// <summary>A run that has read nothing yet.</summary>
    public static GenerationRun Start(GenerationOptions options) => new() { Options = options };
}