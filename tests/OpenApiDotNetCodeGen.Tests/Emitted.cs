namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Writes what an emit stage answered, so a test reads a tree the way a run does. The emitters
/// touch no disk themselves, and they write through the same adapter a run does.
/// </summary>
internal static class Emitted
{
    public static void Write(params IReadOnlyList<GeneratedSource>[] batches) =>
        GeneratedFileWriter.Write(batches.SelectMany(static batch => batch));
}