namespace OpenApiDotNetCodeGen;

/// <summary>Swaps fully emitted staging trees over the live ones, so a failure leaves them intact.</summary>
internal static class OutputTree
{
    /// <summary>
    /// Replaces every target as one step: a target that cannot be replaced is refused before anything
    /// moves, and a failure after that moves back every tree that had already been replaced.
    /// </summary>
    /// <returns>The previous trees that could not be deleted once the new ones were in place.</returns>
    public static IReadOnlyList<string> ReplaceAll(params (string Staging, string Target)[] trees)
    {
        foreach (var (staging, _) in trees)
        {
            // An emitter that wrote nothing still stages an empty tree, so every swap has a source.
            Directory.CreateDirectory(staging);
        }

        foreach (var (_, target) in trees)
        {
            EnsureReplaceable(target);
        }

        var backups = new List<(string Target, string? Backup)>();
        try
        {
            foreach (var (_, target) in trees)
            {
                var parent = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                if (!Directory.Exists(target) && !File.Exists(target))
                {
                    backups.Add((target, null));
                    continue;
                }

                var backup = target + ".old";
                Remove(backup);
                Directory.Move(target, backup);
                backups.Add((target, backup));
            }

            foreach (var (staging, target) in trees)
            {
                Directory.Move(staging, target);
            }
        }
        catch
        {
            Restore(backups);
            throw;
        }

        var kept = new List<string>();
        foreach (var (_, backup) in backups)
        {
            if (backup is null)
            {
                continue;
            }

            try
            {
                Remove(backup);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                kept.Add(backup);
            }
        }

        return kept;
    }

    public static void Remove(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
        else if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>A live tree holding a file that cannot be written is refused before anything moves.</summary>
    private static void EnsureReplaceable(string target)
    {
        if (!Directory.Exists(target))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
        {
            using var probe = new FileStream(
                file,
                FileMode.Open,
                FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete);
        }
    }

    private static void Restore(List<(string Target, string? Backup)> backups)
    {
        for (var index = backups.Count - 1; index >= 0; index--)
        {
            var (target, backup) = backups[index];
            Remove(target);
            if (backup is not null && (Directory.Exists(backup) || File.Exists(backup)))
            {
                Directory.Move(backup, target);
            }
        }
    }
}