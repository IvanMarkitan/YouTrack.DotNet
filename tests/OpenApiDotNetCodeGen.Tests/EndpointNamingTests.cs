namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the feature group a route falls into: the operation's first tag, else the first path
/// segment that names a resource rather than the API's location.
/// </summary>
public sealed class EndpointNamingTests
{
    [Fact]
    public void Group_PrefersTheFirstTag() =>
        Assert.Equal("Clients", EndpointNaming.Group(Operation("/customers", "clients", "people")));

    [Fact]
    public void Group_TurnsATagIntoAClassName() =>
        Assert.Equal("WidgetCatalog", EndpointNaming.Group(Operation("/v1/widgets", "Widget Catalog")));

    [Theory]
    [InlineData("/v1/customers", "Customers")]
    [InlineData("/v2/reports", "Reports")]
    [InlineData("/V1.0/things", "Things")]
    [InlineData("/api/v1/customers", "Customers")]
    [InlineData("/rest/customers", "Customers")]
    [InlineData("/issues", "Issues")]
    [InlineData("/versions", "Versions")]
    [InlineData("/v2ray/nodes", "V2ray")]
    [InlineData("/{id}", "Root")]
    [InlineData("/v1/{id}", "Root")]
    [InlineData("/", "Value")]
    public void Group_SkipsTheSegmentsThatOnlyLocateTheApi(string path, string expected) =>
        Assert.Equal(expected, EndpointNaming.Group(Operation(path)));

    [Fact]
    public void Group_IgnoresABlankTag() =>
        Assert.Equal("Customers", EndpointNaming.Group(Operation("/v1/customers", " ")));

    [Theory]
    [InlineData("/issues/{id}", "issues")]
    [InlineData("/v1/customers/{id}", "v1/customers")]
    [InlineData("/v1/customers", "v1/customers")]
    [InlineData("/api/v1/pets", "api/v1/pets")]
    [InlineData("/rest/customers", "rest/customers")]
    [InlineData("/v2ray/nodes", "v2ray")]
    [InlineData("/versions/thing", "versions")]
    [InlineData("/v1/{id}", "v1")]
    [InlineData("/{id}", "")]
    [InlineData("/", "")]
    public void Prefix_KeepsTheVersionSegmentsAndTheResourceSegment(string path, string expected) =>
        Assert.Equal(expected, EndpointNaming.Prefix(Operation(path)));

    [Fact]
    public void ForGroup_NamesTheResourceSegmentsPastTheVersion()
    {
        var group = EndpointNaming.ForGroup(
            [
                Operation("/v1/customers"),
                Operation("/v1/customers/{id}"),
                Operation("/v1/customers/{id}/orders"),
            ],
            "Customers");

        Assert.Equal(
            new[]
            {
                ("v1/customers", "Base"),
                ("v1/customers/{id}", "ById"),
                ("v1/customers/{id}/orders", "ByIdOrders"),
            },
            group);
    }

    private static OperationInfo Operation(string path, params string[] tags) =>
        new() { Path = path, Verb = "get", Tags = [.. tags] };
}