using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>Everything a generation run needs; the library reads and writes only these paths.</summary>
public sealed record GenerationOptions
{
    /// <summary>The marker generated files carry by default: none, so a slice reads <c>IssuesClient.cs</c>.</summary>
    public const string DefaultFileSuffix = "";

    /// <summary>
    /// The package values a scaffold writes when the author supplies none: obvious placeholders, so
    /// a generated package never claims a version, author, license or URL it was not given. Every
    /// package property is still written, so a scaffolded csproj has the same shape as a hand-made
    /// one; the placeholders make <c>dotnet pack</c> fail until they are replaced.
    /// </summary>
    public const string DefaultPackageVersion = "0.0.0";

    public const string DefaultPackageAuthor = "TODO: author";

    public const string DefaultPackageCopyrightHolder = "TODO: copyright holder";

    /// <summary>
    /// The year a scaffold writes when the author pins none. It is fixed rather than read from the
    /// clock, so two runs a year apart emit the same bytes; an author with another year passes
    /// <c>--package-copyright-year</c> or saves <c>Package:CopyrightYear</c>.
    /// </summary>
    public const string DefaultPackageCopyrightYear = "2026";

    public const string DefaultPackageUrl = "TODO: project URL";

    public const string DefaultPackageTags = "TODO: package tags";

    public const string DefaultPackageLicense = "TODO: license";

    /// <summary>The readme a scaffold packs; drop the file beside the csproj.</summary>
    public const string DefaultPackageReadme = "README.md";

    /// <summary>The icon a scaffold packs; drop the file beside the csproj.</summary>
    public const string DefaultPackageIcon = "icon-128.png";

    public required string SpecPath { get; init; }

    /// <summary>
    /// The document itself, read instead of the file <see cref="SpecPath"/> names. It is how a caller
    /// that already holds the text — a compiler's <c>AdditionalText</c>, say — generates without the
    /// library opening the document; the path still names the run and its folders.
    /// </summary>
    public string? DocumentText { get; init; }

    /// <summary>
    /// What a remote <c>$ref</c> reads, when the caller already holds those documents: the tests
    /// serve them from a table, so a run against a URL needs no socket. A run that sets nothing
    /// fetches over the network, and the compiler-facing build, which reaches none, leaves every
    /// URL external for lint to report.
    /// </summary>
    internal Func<string, Result<JsonObject, DocumentFailure>>? RemoteDocuments { get; init; }

    /// <summary>
    /// Answers the whole file set and writes nothing: no staging tree, no swap, no manifest and no
    /// scaffold. A caller that places the text itself, such as a Roslyn generator adding sources to a
    /// compilation, sets this and reads <see cref="GenerationResult.Files"/>. The folders stay under
    /// <see cref="SdkDirectory"/>, because such a caller names each file by a path relative to one root.
    /// </summary>
    public bool EmitOnly { get; init; }

    public required string SdkDirectory { get; init; }

    /// <summary>Defaults to a folder named after <see cref="ContractsNamespace"/> beside the SDK.</summary>
    public string? ContractsDirectory { get; init; }

    /// <summary>
    /// Treats <see cref="SdkDirectory"/> as the root and writes a <c>&lt;name&gt;Api</c> folder that
    /// holds three projects named with dots: <c>&lt;name&gt;.Api</c> for the interfaces, endpoint
    /// constants and shared surface, <c>&lt;name&gt;.Sdk</c> for the client and its runtime, and
    /// <c>&lt;name&gt;.Contracts</c> for the models. A scaffolded run also writes
    /// <c>&lt;name&gt;.Consumer</c> there. The namespaces do not move, so only project and package
    /// names differ from the two-tree layout.
    /// </summary>
    public bool SplitProjects { get; init; }

    /// <summary>
    /// Writes a <see cref="SplitProjects"/> run's four projects into a <c>&lt;name&gt;Api</c> folder
    /// under <see cref="SdkDirectory"/>. False writes them directly in it, so the root is the folder
    /// that holds them. A two-tree run's folders are chosen by its caller and are unaffected.
    /// </summary>
    public bool Container { get; init; } = true;

    /// <summary>
    /// The name a run gives its tree instead of deriving one from a folder or the document. A
    /// <see cref="SplitProjects"/> run names its container and its dotted projects after it, and a
    /// bare two-tree run names the folders it creates after it. Left null, a split run uses the
    /// document's service name and a bare run uses the name of the folder it writes into.
    /// </summary>
    public string? ProjectName { get; init; }

    /// <summary>Check the document against the official OpenAPI JSON Schema before linting.</summary>
    public bool ValidateAgainstOfficialSchema { get; init; }

    /// <summary>
    /// The namespace of the emitted client and endpoint types; derived from the document's
    /// <c>info.title</c> when omitted.
    /// </summary>
    public string? Namespace { get; init; }

    /// <summary>The namespace of the emitted models; defaults to <c>&lt;Namespace&gt;.Contracts</c>.</summary>
    public string? ContractsNamespace { get; init; }

    /// <summary>The client class; derived from the service name when omitted.</summary>
    public string? ClientClassName { get; init; }

    /// <summary>The API interface; derived from the service name when omitted.</summary>
    public string? ApiInterfaceName { get; init; }

    /// <summary>
    /// The product name used in generated documentation text; derived from the document's
    /// <c>info.title</c> when omitted, with a version tail and words such as <c>API</c> dropped.
    /// </summary>
    public string? ServiceName { get; init; }

    /// <summary>
    /// The base URL to use when the document supplies none. Left null, the client is generated with
    /// no default base URL; a scaffolded client needs one, so the run fails instead of inventing it.
    /// </summary>
    public string? FallbackBaseUrl { get; init; }

    /// <summary>The folder a model no rule matches is written to when the author names none.</summary>
    public const string DefaultFallbackModelDomain = "Shared";

    /// <summary>The model folder a name no rule matches is written to.</summary>
    public string FallbackModelDomain { get; init; } = DefaultFallbackModelDomain;

    /// <summary>
    /// How a model picks its folder: <c>prefix</c> (the leading word of the type name, the
    /// default), <c>flat</c> (every model in <see cref="FallbackModelDomain"/>), <c>beside</c> (the
    /// rule file beside the document), or the path of a JSON rule list. A product's own grouping
    /// lives in that file, not in the generator.
    /// </summary>
    public string? ModelDomains { get; init; }

    /// <summary>
    /// Maps a type name to its model folder, replacing <see cref="ModelDomains"/>; a caller using
    /// this supplies its own folders and gets no fallback warning.
    /// </summary>
    public Func<string, string>? ModelDomainSelector { get; init; }

    /// <summary>
    /// Writes the layout a successful run emitted as a rule file of one <c>exact</c> rule per model,
    /// the shape <see cref="ModelDomains"/> reads back. The file is not rewritten unless this is set.
    /// </summary>
    public string? WriteModelDomains { get; init; }

    /// <summary>
    /// Writes the layout beside the document as <c>&lt;platform&gt;.model-domains.json</c> instead of
    /// naming a path, so the next run can read it back with <c>beside</c>. Ignored when
    /// <see cref="WriteModelDomains"/> names a file.
    /// </summary>
    public bool WriteModelDomainsBeside { get; init; }

    /// <summary>
    /// Writes <see cref="WriteModelDomains"/> as one <c>prefix</c> rule per folder plus the
    /// <c>exact</c> rules a folder's name cannot cover, so a leading-word layout costs about one
    /// line per folder. Ignored without <see cref="WriteModelDomains"/>.
    /// </summary>
    public bool CompactModelDomains { get; init; }

    /// <summary>
    /// Fails instead of warning when a rule file matches no rule for a model. A policy with no
    /// rules, such as <c>prefix</c>, matches every name and never fails this way.
    /// </summary>
    public bool StrictModelDomains { get; init; }

    /// <summary>
    /// Writes every component schema as a draft 2020-12 JSON Schema file under this tree, one per
    /// model folder and type name. Null (the default) writes none, so a run that wants only the
    /// client pays nothing for it.
    /// </summary>
    public string? JsonSchemaDirectory { get; init; }

    /// <summary>
    /// The tail appended to every generated file stem. Empty (the default) writes <c><stem>.cs</c>,
    /// <c>.g.cs</c> marks a file as generated, and any other extension replaces <c>.cs</c>.
    /// </summary>
    public string FileSuffix { get; init; } = DefaultFileSuffix;

    /// <summary>
    /// Writes the two csproj files and the hand-written runtime beside the generated trees, the way
    /// the checked-in projects are laid out. Existing files are kept.
    /// </summary>
    public bool Scaffold { get; init; }

    /// <summary>
    /// Keeps a record of every file a run wrote beside its solution and, on the next run, deletes the
    /// scaffold and generated files it no longer writes while they are unchanged. A file edited since
    /// it was written is kept and reported, so a change never destroys hand work. The CLI turns this
    /// on by default; off, the record is still rewritten but nothing is deleted.
    /// </summary>
    public bool Clean { get; init; }

    /// <summary>
    /// Chains the standard resilience pipeline onto the typed registration: the scaffolded DI
    /// extension calls <c>AddStandardResilienceHandler</c> and the Sdk project references
    /// <c>Microsoft.Extensions.Http.Resilience</c>. Off by default, so a scaffolded package carries no
    /// retry, timeout or circuit-breaker dependency unless its author asks for one.
    /// </summary>
    public bool Resilience { get; init; }

    /// <summary>
    /// Reads a binary response into a <c>byte[]</c> instead of handing back a <see cref="System.IO.Stream"/>.
    /// Off by default: the transport sends with <c>ResponseHeadersRead</c>, so a stream lets a caller
    /// copy a large download to disk as it arrives, while a buffered one holds the whole body in
    /// memory. On, the operation returns <c>ApiResponse&lt;byte[]&gt;</c> and the body is read at once.
    /// </summary>
    public bool BufferBinaryResponses { get; init; }

    /// <summary>The version both scaffolded projects declare; <c>0.0.0</c> until the author supplies one.</summary>
    public string PackageVersion { get; init; } = DefaultPackageVersion;

    /// <summary>The author both scaffolded projects declare; a TODO placeholder until supplied.</summary>
    public string PackageAuthor { get; init; } = DefaultPackageAuthor;

    /// <summary>The copyright holder the scaffold names; it need not be the author handle.</summary>
    public string PackageCopyrightHolder { get; init; } = DefaultPackageCopyrightHolder;

    /// <summary>
    /// The year the scaffold's copyright line names. Fixed at <see cref="DefaultPackageCopyrightYear"/>
    /// unless the run pins one, so a scaffold never depends on the clock.
    /// </summary>
    public string PackageCopyrightYear { get; init; } = DefaultPackageCopyrightYear;

    /// <summary>
    /// The project and repository URL. Not given (<c>None</c>) writes <see cref="DefaultPackageUrl"/>,
    /// and an explicit empty string leaves both properties out.
    /// </summary>
    public Option<string> PackageUrl { get; init; }

    /// <summary>
    /// Tags both scaffolded projects start with. Not given (<c>None</c>) writes
    /// <see cref="DefaultPackageTags"/>, and an explicit empty string leaves the property out.
    /// </summary>
    public Option<string> PackageTags { get; init; }

    /// <summary>
    /// An SPDX license expression. Not given (<c>None</c>) writes <see cref="DefaultPackageLicense"/>,
    /// and an explicit empty string leaves the property out.
    /// </summary>
    public Option<string> PackageLicense { get; init; }

    /// <summary>
    /// The description the SDK package declares. Left null, the scaffold writes
    /// <c>TODO: describe the &lt;project name&gt; package.</c> rather than inventing a product
    /// description.
    /// </summary>
    public string? PackageDescription { get; init; }

    /// <summary>The description the contracts package declares; null behaves as above.</summary>
    public string? PackageContractsDescription { get; init; }

    /// <summary>
    /// The description the Api package declares in a split run; null writes a placeholder, and the
    /// two-tree layout has no Api package to describe.
    /// </summary>
    public string? PackageApiDescription { get; init; }

    /// <summary>
    /// The packed readme path, relative to the project. Not given (<c>None</c>) packs
    /// <see cref="DefaultPackageReadme"/>, and an explicit empty string packs no readme.
    /// </summary>
    public Option<string> PackageReadme { get; init; }

    /// <summary>
    /// The packed icon path, relative to the project. Not given (<c>None</c>) packs
    /// <see cref="DefaultPackageIcon"/>, and an explicit empty string packs no icon.
    /// </summary>
    public Option<string> PackageIcon { get; init; }
}