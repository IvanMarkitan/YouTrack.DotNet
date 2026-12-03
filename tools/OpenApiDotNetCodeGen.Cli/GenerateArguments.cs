namespace OpenApiDotNetCodeGen.Cli;

internal enum ParseOutcome
{
    Valid,
    Help,
    Invalid,
}

/// <summary>Parses the generate form: positional paths plus the naming options.</summary>
internal sealed class GenerateArguments
{
    public string? SpecPath { get; private set; }

    public string? SdkDirectory { get; private set; }

    public string? ContractsDirectory { get; private set; }

    public bool ValidateSchema { get; private set; }

    public string Namespace { get; private set; } = "YouTrack.DotNet";

    public string? ContractsNamespace { get; private set; }

    public string ClientClassName { get; private set; } = "YouTrackClient";

    public string ApiInterfaceName { get; private set; } = "IYouTrackApi";

    public string DiscriminatorAttributeName { get; private set; } = "YouTrackDiscriminator";

    public string ServiceName { get; private set; } = "YouTrack";

    public string FallbackBaseUrl { get; private set; } = "https://youtrack.example.com/api/";

    public string FileSuffix { get; private set; } = GenerationOptions.DefaultFileSuffix;

    public string? Error { get; private set; }

    public string ResolvedContractsNamespace => ContractsNamespace ?? Namespace + ".Contracts";

    public ParseOutcome Parse(string[] args)
    {
        var positional = new List<string>();

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "-h" or "--help":
                    return ParseOutcome.Help;
                case "--validate":
                    ValidateSchema = true;
                    break;
                case "--namespace":
                    if (!Take(args, ref index, out var ns))
                    {
                        return Fail("--namespace needs a value.");
                    }

                    if (!Naming.IsNamespace(ns))
                    {
                        return Fail("--namespace must be a dotted C# namespace, for example Acme.Sdk.");
                    }

                    Namespace = ns;
                    break;
                case "--contracts-namespace":
                    if (!Take(args, ref index, out var contracts))
                    {
                        return Fail("--contracts-namespace needs a value.");
                    }

                    if (!Naming.IsNamespace(contracts))
                    {
                        return Fail(
                            "--contracts-namespace must be a dotted C# namespace, for example Acme.Sdk.Models.");
                    }

                    ContractsNamespace = contracts;
                    break;
                case "--client":
                    if (!Take(args, ref index, out var client))
                    {
                        return Fail("--client needs a value.");
                    }

                    if (!Naming.IsIdentifier(client))
                    {
                        return Fail("--client must be a C# identifier, for example AcmeClient.");
                    }

                    ClientClassName = client;
                    break;
                case "--interface":
                    if (!Take(args, ref index, out var api))
                    {
                        return Fail("--interface needs a value.");
                    }

                    if (!Naming.IsIdentifier(api))
                    {
                        return Fail("--interface must be a C# identifier, for example IAcmeApi.");
                    }

                    ApiInterfaceName = api;
                    break;
                case "--discriminator":
                    if (!Take(args, ref index, out var discriminator))
                    {
                        return Fail("--discriminator needs a value.");
                    }

                    if (!Naming.IsIdentifier(discriminator))
                    {
                        return Fail("--discriminator must be a C# identifier, for example AcmeDiscriminator.");
                    }

                    DiscriminatorAttributeName = discriminator;
                    break;
                case "--service":
                    if (!Take(args, ref index, out var service))
                    {
                        return Fail("--service needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(service))
                    {
                        return Fail("--service must not be empty or whitespace.");
                    }

                    ServiceName = service;
                    break;
                case "--base-url":
                    if (!Take(args, ref index, out var baseUrl))
                    {
                        return Fail("--base-url needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(baseUrl))
                    {
                        return Fail("--base-url must not be empty or whitespace.");
                    }

                    FallbackBaseUrl = baseUrl;
                    break;
                case "--file-suffix":
                    if (!Take(args, ref index, out var suffix))
                    {
                        return Fail("--file-suffix needs a value; use \"\" for plain .cs names.");
                    }

                    FileSuffix = suffix;
                    break;
                default:
                    if (args[index].StartsWith("--", StringComparison.Ordinal))
                    {
                        return Fail($"unknown option '{args[index]}'.");
                    }

                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count is < 2 or > 3)
        {
            return Fail("expected <openapi.json|yaml> <sdk-directory> [contracts-directory].");
        }

        // Path.GetFullPath rejects an empty or blank value with an ArgumentException, so a path is
        // refused here where every other bad argument is.
        if (positional.Exists(static value => string.IsNullOrWhiteSpace(value)))
        {
            return Fail("the spec, sdk and contracts paths must not be empty or whitespace.");
        }

        SpecPath = positional[0];
        SdkDirectory = positional[1];
        ContractsDirectory = positional.Count == 3 ? positional[2] : null;

        if (FileSuffix.Length > 0 &&
            (!FileSuffix.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
             FileSuffix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
             FileSuffix.Contains('/') ||
             FileSuffix.Contains('\\')))
        {
            return Fail("--file-suffix must be empty or end with '.cs' and contain no path characters.");
        }

        return ParseOutcome.Valid;
    }

    public GenerationOptions ToOptions(
        string specPath,
        string sdkDirectory,
        string contractsDirectory) => new()
        {
            SpecPath = specPath,
            SdkDirectory = sdkDirectory,
            ContractsDirectory = contractsDirectory,
            ValidateAgainstOfficialSchema = ValidateSchema,
            Namespace = Namespace,
            ContractsNamespace = ContractsNamespace,
            ClientClassName = ClientClassName,
            ApiInterfaceName = ApiInterfaceName,
            DiscriminatorAttributeName = DiscriminatorAttributeName,
            ServiceName = ServiceName,
            FallbackBaseUrl = FallbackBaseUrl,
            FileSuffix = FileSuffix,
        };

    private ParseOutcome Fail(string message)
    {
        Error = message;
        return ParseOutcome.Invalid;
    }

    private static bool Take(string[] args, ref int index, out string value)
    {
        // An option that follows is a missing value, not a name: "--client --nope" must not
        // declare a class called "--nope", and "--service -h" must not name a product "-h".
        if (index + 1 >= args.Length || IsOption(args[index + 1]))
        {
            value = string.Empty;
            return false;
        }

        value = args[++index];
        return true;
    }

    private static bool IsOption(string token) =>
        token.StartsWith("--", StringComparison.Ordinal) || token == "-h";
}