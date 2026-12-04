using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed class PropertyInfo
{
    public required string JsonName { get; init; }

    public required JsonElement Schema { get; init; }

    public bool Required { get; init; }

    public bool ReadOnly { get; init; }

    public bool Deprecated { get; init; }

    public bool Nullable { get; init; }

    public string? Description { get; init; }
}