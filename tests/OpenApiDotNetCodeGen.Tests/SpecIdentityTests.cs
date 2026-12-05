using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the product name derived from <c>info.title</c>.</summary>
public sealed class SpecIdentityTests
{
    [Theory]
    [InlineData("GitHub v3 REST API", "GitHub")]
    [InlineData("GitHub V2 API", "GitHub")]
    [InlineData("Acme v1.0 Service", "Acme")]
    [InlineData("Acme 2026.3", "Acme")]
    [InlineData("Stripe_2026-11-18", "Stripe")]
    [InlineData("Stripe REST API 2026.3", "Stripe")]
    [InlineData("Pet Store", "PetStore")]
    [InlineData("Veeam Backup API", "VeeamBackup")]
    public void ServiceName_EndsTheTitleAtAVersionTail(string title, string expected)
    {
        var document = new JsonObject
        {
            ["info"] = new JsonObject { ["title"] = title, ["version"] = "1.0" },
        };

        Assert.Equal(expected, SpecIdentity.ServiceName(document, "acme.json"));
    }
}