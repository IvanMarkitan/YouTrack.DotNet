using System.Text.Json;
using System.Text.Json.Serialization;

namespace YouTrack.DotNet;

/// <summary>Serializer settings shared by the generated client.</summary>
internal static class YouTrackJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,

        // A union declares its types with [JsonPolymorphic] and [JsonDerivedType], and
        // System.Text.Json otherwise insists the discriminator be the first property;
        // YouTrack may write it anywhere in the object.
        AllowOutOfOrderMetadataProperties = true,
    };
}