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
    [InlineData("InvoiceLine", "Invoice")]
    [InlineData("PaymentIntent", "Payment")]
    [InlineData("MiscThing", "Misc")]
    [InlineData("V2BillingMeterEvent", "Billing")]
    [InlineData("V10Settings", "Settings")]
    [InlineData("V2rayNodes", "V2ray")]
    [InlineData("V10Thing", "Thing")]
    [InlineData("V1", "V1")]
    [InlineData("V2", "V2")]
    public void LeadingWord_SkipsAVersionPrefix(string typeName, string expected) =>
        Assert.Equal(expected, ModelDomainPolicy.LeadingWord(typeName));

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a\"b", "a\\\"b")]
    [InlineData("a\\b", "a\\\\b")]
    [InlineData("a\rb", "a\\rb")]
    [InlineData("a\nb", "a\\nb")]
    [InlineData("a\tb", "a\\tb")]
    [InlineData("a\u0085b", "a\\u0085b")]
    [InlineData("a\u2028b", "a\\u2028b")]
    [InlineData("a\u2029b", "a\\u2029b")]
    [InlineData("a\u0000b", "a\\u0000b")]
    public void Literal_EscapesEveryCharacterALiteralCannotHold(string value, string expected) =>
        Assert.Equal(expected, Naming.Literal(value));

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