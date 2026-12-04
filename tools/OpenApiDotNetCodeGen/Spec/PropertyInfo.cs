using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed class PropertyInfo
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
    public string? Model { get; set; }
}