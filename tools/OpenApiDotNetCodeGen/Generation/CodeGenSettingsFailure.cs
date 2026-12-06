namespace OpenApiDotNetCodeGen;

/// <summary>
/// Why the settings a run is built from could not be made, as data rather than as a sentence: each
/// case spells the message the run reports.
/// </summary>
public abstract record CodeGenSettingsFailure : CodeGenFailure
{
    /// <summary>The line the run prints for this failure.</summary>
    public abstract override string Message { get; }

    /// <summary>
    /// A suffix that is neither empty nor one extension. The message keeps the parameter name its
    /// <see cref="ArgumentException"/> named, so a caller matching the old text still matches it.
    /// </summary>
    public sealed record SuffixNotAnExtension(string Value) : CodeGenSettingsFailure
    {
        public override string Message =>
            $"the file suffix must be empty or an extension such as '.g.cs': '{Value}'. (Parameter 'suffix')";
    }

    /// <summary>A suffix that names a path where an extension belongs.</summary>
    public sealed record SuffixHasPathCharacters(string Value) : CodeGenSettingsFailure
    {
        public override string Message =>
            $"the file suffix cannot contain path characters: '{Value}'. (Parameter 'suffix')";
    }
}