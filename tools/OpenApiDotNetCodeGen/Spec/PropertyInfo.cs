using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed record PropertyInfo
{
    public required string JsonName { get; init; }

    public required JsonElement Schema { get; init; }

    public bool Required { get; init; }

    public bool ReadOnly { get; init; }

    public bool WriteOnly { get; init; }

    public bool Deprecated { get; init; }

    public bool Nullable { get; init; }

    public string? Description { get; init; }

    /// <summary>
    /// The model the loader registered for this position when the document writes an inline object
    /// here, or <see langword="null"/> for a reference, a union, a free-form object or a scalar.
    /// </summary>
    public string? Model { get; init; }

    public bool Equals(PropertyInfo? other) =>
        other is not null &&
        JsonName == other.JsonName &&
        Required == other.Required &&
        ReadOnly == other.ReadOnly &&
        WriteOnly == other.WriteOnly &&
        Deprecated == other.Deprecated &&
        Nullable == other.Nullable &&
        Description == other.Description &&
        Model == other.Model &&
        NodeEquality.SameSchema(Schema, other.Schema);

    public override int GetHashCode() =>
        NodeEquality.Combine(JsonName.GetHashCode(), NodeEquality.HashSchema(Schema));
}