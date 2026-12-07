using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed record ParameterInfo
{
    public required string Name { get; init; }

    public required string In { get; init; }

    public bool Required { get; init; }

    public required JsonElement Schema { get; init; }

    /// <summary>
    /// True when the parameter's own value may be null, in either spelling. A required parameter
    /// still has no default, so the caller must decide; the type only stops claiming null is
    /// impossible where the document allows it.
    /// </summary>
    public bool Nullable { get; init; }

    public string? Description { get; init; }

    /// <summary>The media type of a parameter described with <c>content</c>.</summary>
    public string? ContentType { get; init; }

    /// <summary>How the value is serialized; defaults to the location's usual style.</summary>
    public string Style { get; init; } = "form";

    public bool Explode { get; init; }

    public bool AllowReserved { get; init; }

    public bool Equals(ParameterInfo? other) =>
        other is not null &&
        Name == other.Name &&
        In == other.In &&
        Required == other.Required &&
        Nullable == other.Nullable &&
        Description == other.Description &&
        ContentType == other.ContentType &&
        Style == other.Style &&
        Explode == other.Explode &&
        AllowReserved == other.AllowReserved &&
        NodeEquality.SameSchema(Schema, other.Schema);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            Name.GetHashCode(),
            NodeEquality.Combine(In.GetHashCode(), NodeEquality.HashSchema(Schema)));
}