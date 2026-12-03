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
        nearest ancestor of the working directory that holds a .git entry.

        options for generation:
          --validate                     check the official OpenAPI JSON Schema first
          --namespace <name>             emitted client namespace (default: YouTrack.DotNet)
          --contracts-namespace <name>   emitted model namespace (default: <namespace>.Contracts)
          --client <name>                emitted client class (default: YouTrackClient)
          --interface <name>             emitted interface (default: IYouTrackApi)
          --discriminator <name>         emitted attribute (default: YouTrackDiscriminator)
          --service <name>               product name in generated docs (default: YouTrack)
          --base-url <url>               fallback server when the document has none
                                         (default: https://youtrack.example.com/api/)
          --file-suffix <suffix>         file name tail (default: none, so <stem>.cs; .g.cs marks)
          --scaffold                     write the csproj pair and runtime when missing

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
          --package-readme <path>        packed readme, relative to the project (default: README.md)
          --package-icon <path>          packed icon, relative to the project (default: icon-128.png)
        pass "" for --package-url, --package-tags, --package-license, --package-readme or
        --package-icon to leave that property out of the csproj instead.

        validate reports whether the document conforms to the official schema and writes nothing.

        refresh downloads a raw YouTrack export, patches it and writes
        <specs>/<platform>_<version>.json:
          --url    OpenAPI export URL (default: the YOUTRACK_URL variable)
          --specs  destination directory (default: specs)
        """;
}