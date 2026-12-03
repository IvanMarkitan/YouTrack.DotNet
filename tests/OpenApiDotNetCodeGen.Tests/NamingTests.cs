namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the naming helpers: the identifier check the CLI applies and the property-name rule.</summary>
public sealed class NamingTests
{
    [Theory]
    [InlineData("AcmeClient")]
    [InlineData("_client")]
    [InlineData("@class")]
    [InlineData("Éclair")]
    public void IsIdentifier_AcceptsNamesCSharpCanDeclare(string value) =>
        Assert.True(Naming.IsIdentifier(value));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("class")]
    [InlineData("--nope")]
    [InlineData("1Client")]
    [InlineData("Acme-Client")]
    [InlineData("Acme.Sdk")]
    [InlineData("@")]
    public void IsIdentifier_RejectsWhatCSharpCannotDeclare(string value) =>
        Assert.False(Naming.IsIdentifier(value));

    [Theory]
    [InlineData("x-legacy-name", "LegacyName")]
    [InlineData("x-expansionResources", "ExpansionResources")]
    [InlineData("legacy-name", "LegacyName")]
    [InlineData("x-", "X")]
    [InlineData("X-legacy", "XLegacy")]
    public void Property_DropsTheExtensionPrefix(string jsonName, string expected) =>
        Assert.Equal(expected, Naming.Property(jsonName));

    [Theory]
    [InlineData("Acme")]
    [InlineData("YouTrack.DotNet")]
    [InlineData("Acme.Sdk.Models")]
    [InlineData("@class.Foo")]
    public void IsNamespace_AcceptsDottedIdentifiers(string value) =>
        Assert.True(Naming.IsNamespace(value));

    [Theory]
    [InlineData("")]
    [InlineData(".Acme")]
    [InlineData("Acme.")]
    [InlineData("Acme..Sdk")]
    [InlineData("Acme.class")]
    [InlineData("Acme Sdk")]
    public void IsNamespace_RejectsEmptyPartsAndKeywords(string value) =>
        Assert.False(Naming.IsNamespace(value));
}