namespace OpenApiDotNetCodeGen.Cli;

/// <summary>
/// The help each command answers with. The root prints every verb, because a bare run generates and
/// a reader arriving at <c>--help</c> needs to see the three verbs beside it; a verb prints its own
/// block only, so <c>refresh --help</c> never lists a generate option and <c>init --help</c> names the
/// questions it asks. The generate blocks share one options list with the root, so the two cannot drift.
/// </summary>
internal static class Usage
{
    /// <summary>The command the help belongs to; <c>root</c> answers with the whole usage block.</summary>
    internal static string For(string command) => command switch
    {
        "generate" => Generate,
        "init" => Init,
        "validate" => Validate,
        "refresh" => Refresh,
        _ => Text,
    };

    private const string UsageLines =
        """
        usage: OpenApiDotNetCodeGen.Cli <openapi.json|yaml> [sdk-directory] [contracts-directory] [options]
               OpenApiDotNetCodeGen.Cli generate [<openapi.json|yaml>] [sdk-directory] [contracts-directory] [options]
               OpenApiDotNetCodeGen.Cli init [<directory>] [--yes] [options]
               OpenApiDotNetCodeGen.Cli validate <openapi.json|yaml>
               OpenApiDotNetCodeGen.Cli refresh [--url <openapi-url>] [--specs <directory>]
        """;

    private const string Intro =
        """
        The document may be JSON or YAML. Generation reads OpenAPI 3.0.x, 3.1.x and 3.2.x.

        A run reads apigen.config.json, the file init writes, from the folder it writes into — the
        --output folder, the sdk directory it is given, or the working directory, never one of its
        parents — and treats its answers as the run's defaults: a flag wins over the file, and the file
        wins over the document or folder derivation. A folder that still holds an older apigen.json, or
        the earlier apigen.config, is read from it when no apigen.config.json sits beside it. With no
        <openapi.json|yaml> the document comes from the
        file's "Spec": { "Path": ... }, read relative to that folder, so a configured project
        regenerates with no arguments. A file that cannot be read, or carries an unknown key, exits 2
        and names the file.

        Without <sdk-directory> the run writes into <working directory>/src/<working directory name>Api/ with
        the project <working directory name> and its contracts project <working directory name>.Contracts
        inside, so a run in a scratch folder stays in that folder. A --split-projects run without one
        reads <working directory>/src as its root and puts its four dotted projects in that same
        container, so the tree lands in
        <working directory>/src/<working directory name>Api/<working directory name>.Api. --no-container
        drops that folder, so either layout writes its projects directly in <working directory>/src.

        --output <directory> names the folder such a run writes into instead of the working directory,
        and that folder's name is what the container and its projects are called unless
        --project-name names them: --output F:\work\Acme gives F:\work\Acme/src/AcmeApi/Acme and
        Acme.Contracts. It cannot be given with <sdk-directory>.

        --project-name <name> names the tree instead of the folder, with or without --split-projects:
        --output F:\work\Acme --project-name Catalog writes F:\work\Acme/src/CatalogApi/Catalog, and a
        --split-projects run given a root takes it in place of the document's name. A pair run that
        gives an sdk directory keeps the names of its folders, so it refuses both together.

        Every product name defaults to the document: info.title with a version tail and words such as
        API and REST dropped, so "Stripe REST API" yields Stripe, StripeClient and IStripeApi; the
        spec file name is used when the title is missing. An option always wins.
        """;

    private const string GenerationOptions =
        """
        options for generation:
          --url <url>                    download the document from this URL instead of reading a
                                         file; the run fetches, patches and writes it to
                                         <working directory>/specs/<platform>_<version>.json, then
                                         generates from that copy
          --rewrite-host <host[:port]>   with --url, the host written into servers[0].url so the
                                         written copy stays installation-neutral
          --redact-scopes <regex>        with --url, the regex matching security scopes to remove
          --validate                     check the official OpenAPI JSON Schema first
          --namespace <name>             emitted client namespace (default: from info.title)
          --contracts-namespace <name>   emitted model namespace (default: <namespace>.Contracts)
          --client <name>                emitted client class (default: <Service>Client)
          --interface <name>             emitted interface (default: I<Service>Api)
          --service <name>               product name in generated docs (default: from info.title)
          --model-domains <policy>       model folder policy: 'prefix' (default, the leading word of
                                         the type name past a leading version word), 'flat' (every
                                         model in the fallback folder), 'beside' (the rule file beside
                                         the document, <platform>.model-domains.json), or a JSON file
                                         with an ordered "rules" array of
                                         { "prefix|suffix|contains|exact": name, "folder": folder }
          --fallback-model-domain <folder>
                                         folder a model no rule matches goes to (default: Shared)
          --write-model-domains [<path>] write the layout the run emitted as a rule file, which
                                         --model-domains reads back; no path writes the file beside
                                         the document, so YouTrack_2026.3.json gives
                                         YouTrack.model-domains.json
          --compact-model-domains        with --write-model-domains, write one prefix rule per name
                                         run a folder holds instead of one exact rule per model
          --strict-model-domains         fail instead of warning when no rule matches a model
          --json-schema <directory>      write every component schema as a draft 2020-12 JSON
                                         Schema file under this tree, one per model folder and
                                         type name
          --base-url <url>               base URL used when the document has none; a scaffolded run
                                         needs a real one (default:
                                         https://<service>.example.com/api/, which a scaffolding
                                         run refuses — pass --no-scaffold to accept it)
          --file-suffix <suffix>         file name tail (default: none, so <stem>.cs; .g.cs marks)
          --scaffold                     write the csproj pair, their solution and runtime when
                                         missing (the default)
          --no-scaffold                  write the generated sources only
          --clean                        delete a stale scaffold or generated file a previous run wrote and
                                         this run no longer writes, unless it was edited since (the
                                         default); the run records every file it wrote in
                                         <solution>.apigen.manifest.json
          --no-clean                     leave stale files in place; the record is still rewritten but
                                         nothing is deleted
          --resilience                   chain the standard resilience handler onto the scaffolded
                                         typed registration and reference
                                         Microsoft.Extensions.Http.Resilience (default: off, so the
                                         package gains no retry, timeout or circuit-breaker
                                         dependency)
          --buffer-binary                read a binary response into a byte[] instead of handing
                                         back a stream (default: off, so a caller copies a large
                                         download as it arrives without the client holding it)
          --output <directory>           root a run with no sdk directory writes into (default: the
                                         working directory; the folder's name names the tree
                                         unless --project-name does)
          --project-name <name>          name of the projects and of the <name>Api folder that
                                         holds them (default: the root folder's name, or the
                                         document's for a split run given an sdk directory)
          --split-projects               write <name>Api/<name>.Api, <name>.Sdk and
                                         <name>.Contracts under the root (default: the working
                                         directory's src), plus a <name>.Consumer project when
                                         scaffolding
          --container                    write the <name>Api folder that holds the projects (the
                                         default)
          --no-container                 write the projects directly in the root, with no <name>Api
                                         folder above them
        """;

    private const string PackageOptions =
        """
        package options apply to --scaffold only; every package property is written, and a value the author
        leaves out becomes a placeholder that keeps the package from packing until it is replaced:
          --package-version <version>    package version (default: 0.0.0)
          --package-author <author>      package author (default: TODO: author)
          --package-copyright-holder <name>
                                         copyright holder (default: TODO: copyright holder)
          --package-copyright-year <year> copyright year (default: 2026)
          --package-url <url>            project and repository URL (default: TODO: project URL)
          --package-tags <tags>          tags, the kind appends its own (default: TODO: package tags)
          --package-license <spdx>       license expression (default: TODO: license)
          --package-description <text>   description of the SDK package
                                         (default: TODO: describe the <project name> package.)
          --package-contracts-description <text>
                                         description of the contracts package
                                         (default: TODO: describe the <project name> package.)
          --package-api-description <text>
                                         description of the Api package of a --split-projects run
                                         (default: TODO: describe the <project name> package.)
          --package-readme <path>        packed readme, relative to the project (default: README.md)
          --package-icon <path>          packed icon, relative to the project (default: icon-128.png)
        pass "" for --package-url, --package-tags, --package-license, --package-readme or
        --package-icon to leave that property out of the csproj instead.
        """;

    private const string ValidateNote =
        "validate reports whether the document conforms to the official schema and writes nothing.";

    private const string RefreshOptions =
        """
        refresh downloads a raw OpenAPI export, patches it and writes
        <specs>/<platform>_<version>.json:
          --url            OpenAPI export URL (default: the OPENAPI_URL variable)
          --specs          destination directory (default: specs)
          --rewrite-host   host[:port] written into servers[0].url so a checked-in spec stays
                           installation-neutral (default: keep the export's own host)
          --redact-scopes  regex matching security scopes to remove, such as a token the export
                           carries (default: keep every scope)
        """;

    private const string StatusNote =
        """
        status labels are colored on a terminal; output redirected to a file or a pipe, TERM=dumb and
        a set NO_COLOR keep them plain.
        """;

    internal const string Text =
        UsageLines
        + "\n\n"
        + Intro
        + "\n\n"
        + GenerationOptions
        + "\n\n"
        + PackageOptions
        + "\n\n"
        + ValidateNote
        + "\n\n"
        + RefreshOptions
        + "\n\n"
        + StatusNote;

    internal const string Generate =
        """
        usage: OpenApiDotNetCodeGen.Cli generate [<openapi.json|yaml>] [sdk-directory] [contracts-directory] [options]
               OpenApiDotNetCodeGen.Cli generate --url <openapi-url> [options]

        A bare run with no verb is this command. The document may be a path or, with --url, a URL the
        run downloads first: the export is patched and written to
        <working directory>/specs/<platform>_<version>.json, and the run then generates from that file,
        so the tree a URL run emits is the one the written document reproduces. JSON and YAML are read,
        and the versions are OpenAPI 3.0.x, 3.1.x and 3.2.x. A configured project reads the document and
        the answers from apigen.config.json, which init writes, when no path or --url is given.
        """
        + "\n\n"
        + GenerationOptions
        + "\n\n"
        + PackageOptions
        + "\n\n"
        + StatusNote;

    internal const string Validate =
        """
        usage: OpenApiDotNetCodeGen.Cli validate <openapi.json|yaml>

        Reports whether the document conforms to the official OpenAPI JSON Schema and writes nothing.
        It prints the version it read and one line per finding, and exits 0 when the document conforms
        and 2 when it does not or no document is given.
        """
        + "\n\n"
        + StatusNote;

    internal const string Refresh =
        """
        usage: OpenApiDotNetCodeGen.Cli refresh [--url <openapi-url>] [--specs <directory>]

        Downloads a raw OpenAPI export, patches it and writes <specs>/<platform>_<version>.json: the
        platform comes from info.title and the version from info.version. A patched document that still
        has a problem prints it under problems: and exits 1, a failed download or write exits 1, and bad
        arguments or a lint rejection exit 2. Generate --url runs the same download before it generates.
        """
        + "\n\n"
        + RefreshOptions
        + "\n\n"
        + StatusNote;

    internal const string Init =
        """
        usage: OpenApiDotNetCodeGen.Cli init [<directory>] [--yes] [options]

        Asks the questions a project needs answered and writes them to <directory>/apigen.config.json
        (default: the working directory). A folder holding an older apigen.json or apigen.config is read
        from it, and the answers are written to apigen.config.json beside it. The body is shaped like an
        appsettings.json —
        PascalCase sections, real booleans, no secrets — so a later generate run in that folder reads
        the saved answers as its defaults. A document the answers name is opened only to write the
        model-domain rule file beside it: nothing is written under src/, no generate runs, and no
        token or credential is asked for.

        A rerun updates the file in place: each question offers the saved answer as its default, and a
        blank answer keeps it. --yes, and a run that gives flags only, asks nothing and takes the
        saved answer and then the documented default, so it can run unattended.

        An interactive run reads the answers back before writing them — the file, the project and its
        layout, the namespaces, the document, the model domains, the file suffix and the package
        values — and asks `write? (Y/n)`; answering n writes nothing and exits 0. --yes and a
        flags-only run show no review and ask nothing.

        questions and their defaults:
          project name             the folder's own name
          split projects           no, the two-tree layout
          container folder         yes, a <name>Api folder that holds the projects
          client namespace         the project name when it is a dotted namespace, else its
                                   PascalCase words
          contracts namespace      <client namespace>.Contracts
          document path            none; a generate run with no positional still needs one
          model domains            prefix, the leading word of the type name
          fallback model domain    Shared
          file suffix              none, so a file reads <stem>.cs
          package version          0.0.0
          package author           TODO: author
          package copyright holder TODO: copyright holder
          package copyright year   2026
          project URL              TODO: project URL
          package tags             TODO: package tags
          license                  TODO: license
          SDK, contracts and Api descriptions
                                   TODO: describe the <project name> package.
          packed readme            README.md
          packed icon              icon-128.png

        answer `none` to clear an optional answer, so the generator's own default applies again.

        A document path also writes <platform>.model-domains.json beside the document — one prefix
        rule per model folder — when no such file exists yet, so a `beside` policy has something to
        read; a rerun keeps the file rather than overwriting it. A path typed from another folder is
        tried there and saved in the configured folder's terms, so a later generate run finds it.

        options:
          --yes                            write the defaults without asking a question
          --spec <path>                    the document a generate run starts from
          --project-name <name>            names the <name>Api folder and its projects
          --split-projects                 write <name>Api/<name>.Api, <name>.Sdk and the rest
          --no-split-projects              keep the two-tree layout over a saved split answer
          --container                      write the <name>Api folder that holds the projects
          --no-container                   write the projects directly in the root instead
          --namespace <name>               emitted client namespace
          --contracts-namespace <name>     emitted model namespace
          --model-domains <policy>         'prefix', 'flat', 'beside' or a JSON rule file
          --fallback-model-domain <folder> folder a model no rule matches goes to
          --file-suffix <suffix>           file-name tail; "" for plain .cs names
          --package-version <version>      package version
          --package-author <author>        package author
          --package-copyright-holder <name> copyright holder
          --package-copyright-year <year>  copyright year
          --package-url <url>              project and repository URL
          --package-tags <tags>            package tags
          --package-license <spdx>         license expression
          --package-description <text>     SDK package description
          --package-contracts-description <text> contracts package description
          --package-api-description <text> Api package description of a split run
          --package-readme <path>          packed readme, relative to the project
          --package-icon <path>            packed icon, relative to the project
        """;
}