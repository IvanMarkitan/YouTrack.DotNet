namespace OpenApiDotNetCodeGen;

/// <summary>
/// Why a downloaded export could not be read or named, as data rather than as a sentence: each case
/// spells the message the run reports.
/// </summary>
public abstract record ExportFailure : CodeGenFailure
{
    /// <summary>The line the run prints for this failure.</summary>
    public abstract override string Message { get; }

    /// <summary>The response body parsed, but it is not an object, and an OpenAPI document is one.</summary>
    public sealed record NotJsonObject : ExportFailure
    {
        public override string Message => "the response is not a JSON object.";
    }

    /// <summary>The document carries no <c>info</c> block to name it by.</summary>
    public sealed record NoInfoBlock : ExportFailure
    {
        public override string Message => "the document has no info block.";
    }

    /// <summary>The <c>info</c> block carries no <c>version</c>.</summary>
    public sealed record NoVersion : ExportFailure
    {
        public override string Message => "the document has no info.version.";
    }

    /// <summary>The <c>info</c> block carries no <c>title</c> to take a platform name from.</summary>
    public sealed record NoTitle : ExportFailure
    {
        public override string Message => "the document has no info.title to name the spec after.";
    }

    /// <summary>Every character was one no file name accepts, so nothing is left to name it after.</summary>
    public sealed record UnusableName(string Value) : ExportFailure
    {
        public override string Message => $"'{Value}' cannot be used in a file name.";
    }
}