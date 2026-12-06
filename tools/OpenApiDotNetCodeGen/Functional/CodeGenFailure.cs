namespace OpenApiDotNetCodeGen;

/// <summary>
/// Why a run could not do what it was asked, as data rather than as a sentence: a case carries what it
/// needs and spells the detail the run reports, while putting that detail on an <c>error:</c> line and
/// choosing the exit code belongs to the CLI.
/// </summary>
public abstract record CodeGenFailure
{
    /// <summary>The detail the run reports, without the <c>error:</c> label or a position.</summary>
    public abstract string Message { get; }

    /// <summary>
    /// An exception no case describes, which is where a failure the tool did not expect ends up. The
    /// message is the one the runtime wrote, because there is no data left to carry.
    /// </summary>
    public sealed record Unhandled(string Reason) : CodeGenFailure
    {
        public override string Message => Reason;
    }
}