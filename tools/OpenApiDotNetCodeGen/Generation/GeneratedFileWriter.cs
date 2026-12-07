using System.Text;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The one place a run opens a file for writing: every source, project file, manifest, rule file and
/// downloaded spec goes through here. Nothing else in the library names a write API, so the whole
/// output of a run exists as text before a single byte is written.
/// </summary>
internal static class GeneratedFileWriter
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Writes one source where it belongs.</summary>
    public static void Write(GeneratedSource source) => Text(source.Path, source.Text);

    /// <summary>Writes every source, in the order given.</summary>
    public static void Write(IEnumerable<GeneratedSource> sources)
    {
        foreach (var source in sources)
        {
            Write(source);
        }
    }

    /// <summary>
    /// Creates the folder <paramref name="path"/> sits in when it is missing, then writes
    /// <paramref name="text"/> as UTF-8 without a byte-order mark. The text lands exactly as given:
    /// the caller decides its line endings.
    /// </summary>
    public static void Text(string path, string text)
    {
        EnsureFolder(path);
        File.WriteAllText(path, text, Utf8);
    }

    /// <summary>
    /// Replaces <paramref name="path"/> through a sibling and a move, and takes the sibling out again
    /// when either step fails, so a write that cannot land leaves the previous file and nothing else
    /// behind. The write's failure is the one the caller has to see, so a sibling that cannot be
    /// removed either is not allowed to replace it with a second exception.
    /// </summary>
    public static void Replace(string path, string text)
    {
        EnsureFolder(path);
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, text, Utf8);
            Framework.MoveFile(temporary, path, overwrite: true);
        }
        catch
        {
            DeleteLeftover(temporary);
            throw;
        }
    }

    /// <summary>
    /// Removes the sibling a failed write left behind. A delete that fails too answers nothing: the
    /// write's exception is already on its way to the caller, and a second one would hide it.
    /// </summary>
    private static void DeleteLeftover(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
    }

    /// <summary>Creates the folder a path sits in, so a write never fails on a missing tree.</summary>
    private static void EnsureFolder(string path)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
        }
    }
}