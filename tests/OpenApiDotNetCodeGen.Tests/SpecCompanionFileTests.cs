namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards where a rule file beside a document is named and expected.</summary>
public sealed class SpecCompanionFileTests
{
    [Theory]
    [InlineData("YouTrack_2026.3.json", "YouTrack.model-domains.json")]
    [InlineData("YouTrack_2027.1.yaml", "YouTrack.model-domains.json")]
    [InlineData("StripeRaw.json", "StripeRaw.model-domains.json")]
    [InlineData("acme_v2.json", "acme.model-domains.json")]
    [InlineData("my_api_v1.json", "my_api.model-domains.json")]
    [InlineData("v1_only.json", "v1_only.model-domains.json")]
    [InlineData("no_version_here.json", "no_version_here.model-domains.json")]
    public void ModelDomains_IsNamedAfterThePlatformAndSitsBesideTheSpec(string specName, string expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), "specs");
        var path = SpecCompanionFile.ModelDomains(Path.Combine(directory, specName));

        Assert.Equal(Path.Combine(directory, expected), path);
    }
}