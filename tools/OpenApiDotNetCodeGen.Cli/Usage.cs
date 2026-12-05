namespace OpenApiDotNetCodeGen.Cli;

internal static class Usage
{
    internal const string Text = """
        usage: OpenApiDotNetCodeGen.Cli <openapi.json|yaml> [sdk-directory] [contracts-directory] [options]
               OpenApiDotNetCodeGen.Cli validate <openapi.json|yaml>
               OpenApiDotNetCodeGen.Cli refresh [--url <openapi-url>] [--specs <directory>]

        The document may be JSON or YAML. Generation reads OpenAPI 3.0.x, 3.1.x and 3.2.x.

        Without <sdk-directory> the run writes into <repository root>/src/<root folder name> and its
        contracts project beside it as <root folder name>.Contracts; the repository root is the
        nearest ancestor of the working directory that holds a .git entry. A --split-projects run
        without one reads <repository root>/src as its root, so the tree lands in
        <repository root>/src/<name>Api.

        Every product name defaults to the document: info.title with a version tail and words such as
        API and REST dropped, so "Stripe REST API" yields Stripe, StripeClient and IStripeApi; the
        spec file name is used when the title is missing. An option always wins.

        options for generation:
          --validate                     check the official OpenAPI JSON Schema first
          --namespace <name>             emitted client namespace (default: from info.title)
          --contracts-namespace <name>   emitted model namespace (default: <namespace>.Contracts)
          --client <name>                emitted client class (default: <Service>Client)
          --interface <name>             emitted interface (default: I<Service>Api)
          --discriminator <name>         emitted attribute (default: <Service>Discriminator)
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
          --base-url <url>               base URL used when the document has none; a scaffold needs a
                                         real one
                                         (default: https://<service>.example.com/api/)
          --file-suffix <suffix>         file name tail (default: none, so <stem>.cs; .g.cs marks)
          --scaffold                     write the csproj pair, their solution and runtime when missing
          --split-projects               write <name>Api/<name>.Api, <name>.Sdk and
                                         <name>.Contracts under the sdk directory (default: the
                                         repository's src), plus a <name>.Consumer project when
                                         scaffolding

        package options apply to --scaffold only; every package property is written, and a value the author
        leaves out becomes a placeholder that keeps the package from packing until it is replaced:
          --package-version <version>    package version (default: 0.0.0)
          --package-author <author>      package author (default: TODO: author)
          --package-copyright-holder <name>
                                         copyright holder (default: TODO: copyright holder)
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

        validate reports whether the document conforms to the official schema and writes nothing.

        refresh downloads a raw OpenAPI export, patches it and writes
        <specs>/<platform>_<version>.json:
          --url            OpenAPI export URL (default: the OPENAPI_URL variable)
          --specs          destination directory (default: specs)
          --rewrite-host   host[:port] written into servers[0].url so a checked-in spec stays
                           installation-neutral (default: keep the export's own host)
          --redact-scopes  regex matching security scopes to remove, such as a token the export
                           carries (default: keep every scope)
        """;
}