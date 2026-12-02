using System.Text.Json;

namespace YouTrack.DotNet.Generator;

internal sealed class ParameterInfo
{
    public required string Name { get; init; }

    public required string In { get; init; }

    public bool Required { get; init; }

    public required JsonElement Schema { get; init; }

    public string? Description { get; init; }

    /// <summary>The media type of a parameter described with <c>content</c>.</summary>
    public string? ContentType { get; init; }

    /// <summary>How the value is serialized; defaults to the location's usual style.</summary>
    public string Style { get; init; } = "form";

    public bool Explode { get; init; }

    public bool AllowReserved { get; init; }
}