namespace OpenApiDotNetCodeGen;

/// <summary>
/// One generated file as data: the path it belongs at and the exact text to write there. Every emit
/// stage answers these rather than writing, and <see cref="GenerationResult.Files"/> hands the same
/// set back, so no code under <c>Emitting</c> or <c>Planning</c> opens a file and a caller can place
/// the text itself.
/// </summary>
/// <param name="Path">The absolute path the file belongs at.</param>
/// <param name="Text">The exact text, with CRLF and without a byte-order mark.</param>
public sealed record GeneratedSource(string Path, string Text);