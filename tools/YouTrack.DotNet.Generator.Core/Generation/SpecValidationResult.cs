namespace YouTrack.DotNet.Generator;

/// <summary>The outcome of <see cref="CodeGenerator.Validate"/>; never writes a file.</summary>
public sealed record SpecValidationResult
{
    /// <summary>A read or parse failure, already phrased for the <c>error:</c> line.</summary>
    public string? Error { get; init; }

    public string? Version { get; init; }

    public IReadOnlyList<SchemaFinding> Findings { get; init; } = [];

    public bool Conforms => Error is null && Findings.Count == 0;
}