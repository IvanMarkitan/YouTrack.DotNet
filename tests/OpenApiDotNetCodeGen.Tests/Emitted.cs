namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Writes what an emit stage answered, so a test reads a tree the way a run does. The emitters
/// touch no disk themselves; in production <see cref="CodeGenerator"/> is the only writer.
/// </summary>
internal static class Emitted
{
    public static void Write(params IReadOnlyList<GeneratedSource>[] batches)
    {
        foreach (var source in batches.SelectMany(static batch => batch))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(source.Path)!);
            File.WriteAllText(source.Path, source.Text);
        }
    }
}