namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the staging swap: both trees land together, and a refused swap loses nothing.</summary>
public sealed class OutputTreeTests
{
    [Fact]
    public void ReplaceAll_CommitsBothTreesAndDropsThePreviousOnes()
    {
        var root = Scratch();
        try
        {
            var models = Path.Combine(root, "Models");
            var features = Path.Combine(root, "Features");
            Write(models, "Previous.cs");
            Write(features, "PreviousClient.cs");
            var modelsStaging = models + ".tmp";
            Write(modelsStaging, "Next.cs");
            var featuresStaging = features + ".tmp";
            Write(featuresStaging, "NextClient.cs");

            var kept = OutputTree.ReplaceAll(
                (modelsStaging, models),
                (featuresStaging, features));

            Assert.Empty(kept);
            Assert.Equal(["Next.cs"], Names(models));
            Assert.Equal(["NextClient.cs"], Names(features));
            Assert.False(Directory.Exists(models + ".old"));
            Assert.False(Directory.Exists(features + ".old"));
            Assert.False(Directory.Exists(modelsStaging));
            Assert.False(Directory.Exists(featuresStaging));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ReplaceAll_CommitsAnEmptyTreeWhenNothingWasStaged()
    {
        var root = Scratch();
        try
        {
            var models = Path.Combine(root, "Models");
            Write(models, "Previous.cs");
            var staging = models + ".tmp";

            var kept = OutputTree.ReplaceAll((staging, models));

            Assert.Empty(kept);
            Assert.Empty(Names(models));
            Assert.False(Directory.Exists(staging));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ReplaceAll_LeavesBothTreesWhenOneCannotBeReplaced()
    {
        var root = Scratch();
        try
        {
            var models = Path.Combine(root, "Models");
            var features = Path.Combine(root, "Features");
            Write(models, "Keep.cs");
            var locked = Write(features, "Locked.cs");
            File.SetAttributes(locked, FileAttributes.ReadOnly);
            var modelsStaging = models + ".tmp";
            Write(modelsStaging, "Next.cs");
            var featuresStaging = features + ".tmp";
            Write(featuresStaging, "NextClient.cs");

            Assert.Throws<UnauthorizedAccessException>(() => OutputTree.ReplaceAll(
                (modelsStaging, models),
                (featuresStaging, features)));

            Assert.Equal(["Keep.cs"], Names(models));
            Assert.Equal(["Locked.cs"], Names(features));
            Assert.True(Directory.Exists(modelsStaging));
            Assert.True(Directory.Exists(featuresStaging));
            Assert.False(Directory.Exists(models + ".old"));
            Assert.False(Directory.Exists(features + ".old"));
        }
        finally
        {
            ClearReadOnly(root);
            Directory.Delete(root, recursive: true);
        }
    }

    private static string Write(string directory, string name)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, name);
        return path;
    }

    private static string[] Names(string directory) =>
        Directory
            .GetFiles(directory, "*", SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static void ClearReadOnly(string directory)
    {
        foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "youtrack-generator-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}