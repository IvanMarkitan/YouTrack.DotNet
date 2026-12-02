namespace YouTrack.DotNet.Generator;

/// <summary>Everything a generation run needs; the library reads and writes only these paths.</summary>
public sealed record GenerationOptions
{
    public required string SpecPath { get; init; }

    public required string SdkDirectory { get; init; }

    /// <summary>Defaults to a <c>YouTrack.DotNet.Contracts</c> folder beside the SDK directory.</summary>
    public string? ContractsDirectory { get; init; }

    /// <summary>Check the document against the official OpenAPI JSON Schema before linting.</summary>
    public bool ValidateAgainstOfficialSchema { get; init; }
}