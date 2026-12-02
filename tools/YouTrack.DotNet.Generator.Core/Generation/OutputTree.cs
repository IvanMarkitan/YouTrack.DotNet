namespace YouTrack.DotNet.Generator;

/// <summary>Moves a fully emitted staging tree over the live one, so a failure leaves it intact.</summary>
internal static class OutputTree
{
    public static void Replace(string staging, string target)
    {
        var parent = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        Remove(target);
        Directory.Move(staging, target);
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
}