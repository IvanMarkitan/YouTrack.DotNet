namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the rule file a run cannot use: each mistake is a case carrying its own message.</summary>
public sealed class ModelDomainPolicyTests
{
    [Fact]
    public void For_ReportsARuleFileMissingBesideTheDocument()
    {
        var directory = Scratch();
        try
        {
            var specPath = Path.Combine(directory, "ledger.json");
            File.WriteAllText(specPath, "{}");

            var policy = ModelDomainPolicy.For(ModelDomainPolicy.Beside, "Entities", specPath);

            Assert.True(policy.Failed);
            var failure = Assert.IsType<ModelDomainFailure.MissingRuleFile>(policy.Failure);
            Assert.Contains("ledger.model-domains.json", failure.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Load_ReportsAPathThatCannotBeRead()
    {
        var policy = ModelDomainPolicy.Load("\0bad", "Entities");

        Assert.True(policy.Failed);
        Assert.IsType<ModelDomainFailure.UnreadableFile>(policy.Failure);
        Assert.Contains("cannot be read", policy.Failure.Message);
    }

    [Theory]
    [InlineData("{ not json", typeof(ModelDomainFailure.NotJson))]
    [InlineData("[ ]", typeof(ModelDomainFailure.NoRules))]
    [InlineData("{ \"rules\": [ 5 ] }", typeof(ModelDomainFailure.RuleNotObject))]
    [InlineData("{ \"rules\": [ { \"folder\": \"Billing\" } ] }", typeof(ModelDomainFailure.NoMatcher))]
    [InlineData("{ \"rules\": [ { \"prefix\": \"A\", \"folder\": \"a/b\" } ] }", typeof(ModelDomainFailure.NoFolder))]
    public void Load_ReportsEachRuleFileMistakeAsItsOwnCase(string content, Type expected)
    {
        var directory = Scratch();
        try
        {
            var path = Path.Combine(directory, "domains.json");
            File.WriteAllText(path, content);

            var policy = ModelDomainPolicy.Load(path, "Entities");

            Assert.True(policy.Failed);
            Assert.IsType(expected, policy.Failure);
            Assert.StartsWith("model domains:", policy.Failure!.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void For_ReadsThePolicyWords()
    {
        Assert.True(ModelDomainPolicy.For(null, "Entities", "spec.json").Succeeded);
        Assert.True(ModelDomainPolicy.For("flat", "Entities", "spec.json").Value.IsFlat);
        Assert.True(ModelDomainPolicy.For("prefix", "Entities", "spec.json").Value.FilePath is null);
    }

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "openaidotnetcodegen-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}