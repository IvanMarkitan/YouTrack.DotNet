namespace OpenApiDotNetCodeGen;

/// <summary>
/// One generated file as data: the path it belongs at and the exact text to write there. An emit
/// stage returns these, so no code under <c>Emitting</c> or <c>Planning</c> opens a file.
/// </summary>
internal sealed record GeneratedSource(string Path, string Text);