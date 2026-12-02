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

                    Namespace = ns;
                    break;
                case "--contracts-namespace":
                    if (!Take(args, ref index, out var contracts))
                    {
                        return Fail("--contracts-namespace needs a value.");
                    }

                    ContractsNamespace = contracts;
                    break;
                case "--client":
                    if (!Take(args, ref index, out var client))
                    {
                        return Fail("--client needs a value.");
                    }

                    ClientClassName = client;
                    break;
                case "--interface":
                    if (!Take(args, ref index, out var api))
                    {
                        return Fail("--interface needs a value.");
                    }

                    ApiInterfaceName = api;
                    break;
                case "--discriminator":
                    if (!Take(args, ref index, out var discriminator))
                    {
                        return Fail("--discriminator needs a value.");
                    }

                    DiscriminatorAttributeName = discriminator;
                    break;
                case "--service":
                    if (!Take(args, ref index, out var service))
                    {
                        return Fail("--service needs a value.");
                    }

                    ServiceName = service;
                    break;
                case "--base-url":
                    if (!Take(args, ref index, out var baseUrl))
                    {
                        return Fail("--base-url needs a value.");
                    }

                    FallbackBaseUrl = baseUrl;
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

        SpecPath = positional[0];
        SdkDirectory = positional[1];
        ContractsDirectory = positional.Count == 3 ? positional[2] : null;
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
        };

    private ParseOutcome Fail(string message)
    {
        Error = message;
        return ParseOutcome.Invalid;
    }

    private static bool Take(string[] args, ref int index, out string value)
    {
        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            return false;
        }

        value = args[++index];
        return true;
    }
}