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
    public void Group_SkipsTheSegmentsThatOnlyLocateTheApi(string path, string expected) =>
        Assert.Equal(expected, EndpointNaming.Group(Operation(path)));

    [Fact]
    public void Group_IgnoresABlankTag() =>
        Assert.Equal("Customers", EndpointNaming.Group(Operation("/v1/customers", " ")));

    private static OperationInfo Operation(string path, params string[] tags) =>
        new() { Path = path, Verb = "get", Tags = [.. tags] };
}