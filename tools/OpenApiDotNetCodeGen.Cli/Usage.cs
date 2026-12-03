namespace OpenApiDotNetCodeGen.Cli;

internal static class Usage
{
    internal const string Text = """
        usage: OpenApiDotNetCodeGen.Cli <openapi.json|yaml> <sdk-directory> [contracts-directory] [options]
               OpenApiDotNetCodeGen.Cli validate <openapi.json|yaml>
               OpenApiDotNetCodeGen.Cli refresh [--url <openapi-url>] [--specs <directory>]

        The document may be JSON or YAML. Generation reads OpenAPI 3.0.x, 3.1.x and 3.2.x.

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
          --file-suffix <suffix>         generated file marker (default: .g.cs; "" for .cs)

        validate reports whether the document conforms to the official schema and writes nothing.

        refresh downloads a raw YouTrack export, patches it and writes
        <specs>/<platform>_<version>.json:
          --url    OpenAPI export URL (default: the YOUTRACK_URL variable)
          --specs  destination directory (default: specs)
        """;
}