using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the local JSON pointer resolution its <c>$ref</c>s rely on.</summary>
public sealed class JsonPointersTests
{
    [Fact]
    public void Resolve_DecodesAPercentEncodedSegment()
    {
        var root = JsonNode.Parse("""{"a b": {"c": 1}, "a/b": 2, "til~de": 3}""")!.AsObject();

        Assert.Equal(1, JsonPointers.Resolve(root, "#/a%20b/c")!.GetValue<int>());
        Assert.Equal(2, JsonPointers.Resolve(root, "#/a~1b")!.GetValue<int>());
        Assert.Equal(3, JsonPointers.Resolve(root, "#/til~0de")!.GetValue<int>());
    }

    [Fact]
    public void Resolve_TreatsAPercentSignThatStartsNoEscapeAsALiteral()
    {
        var root = JsonNode.Parse("""{"100%": 1}""")!.AsObject();

        Assert.Equal(1, JsonPointers.Resolve(root, "#/100%")!.GetValue<int>());
    }
}