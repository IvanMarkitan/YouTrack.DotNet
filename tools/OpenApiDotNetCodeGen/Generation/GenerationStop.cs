namespace OpenApiDotNetCodeGen;

/// <summary>
/// Why a stage stopped the run, and the run as far as it got — so a failure still reports the
/// findings, counts and paths the caller would otherwise not see. The cases are closed: a new reason
/// to stop is a new case, and <c>CodeGenerator.Failed</c> reads the hierarchy once.
/// </summary>
internal abstract record GenerationStop
{
    private GenerationStop(GenerationRun run) => Run = run;

    /// <summary>The run as it stood when the stage that stopped it was entered.</summary>
    internal GenerationRun Run { get; }

    /// <summary>An expected failure; the CLI prints its message and answers exit code 2.</summary>
    internal sealed record Fatal(GenerationRun Run, CodeGenFailure Failure) : GenerationStop(Run);

    /// <summary>The document failed the official-schema check, which is a status rather than a failure.</summary>
    internal sealed record SchemaInvalid(GenerationRun Run) : GenerationStop(Run);

    /// <summary>The lint found at least one error, which stops the run before it repairs anything.</summary>
    internal sealed record LintErrors(GenerationRun Run) : GenerationStop(Run);
}