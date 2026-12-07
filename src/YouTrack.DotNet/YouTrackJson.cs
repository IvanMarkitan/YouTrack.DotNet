using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace YouTrack.DotNet;

/// <summary>Serializer settings shared by the generated client.</summary>
internal static class YouTrackJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        // The metadata comes from the generated context, so a trimmed or AOT-published
        // build still reads and writes the models; a type the context does not list
        // throws rather than being resolved by reflection at run time.
        TypeInfoResolver = YouTrackJsonContext.Default,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,

        // A union declares its types with [JsonPolymorphic] and [JsonDerivedType], and
        // System.Text.Json otherwise insists the discriminator be the first property;
        // YouTrack may write it anywhere in the object.
        AllowOutOfOrderMetadataProperties = true,
    };

    /// <summary>
    /// The metadata for <typeparamref name="T"/> as <see cref="Options"/> configures it, which
    /// the client passes to the serializer in place of the options object: the reflection
    /// overloads cannot be analyzed by a trimmed or AOT-published build.
    /// </summary>
    internal static JsonTypeInfo<T> TypeInfo<T>() =>
        (JsonTypeInfo<T>)(((IJsonTypeInfoResolver)YouTrackJsonContext.Default)
            .GetTypeInfo(typeof(T), Options)
            ?? throw new NotSupportedException(
                $"The generated context lists no metadata for {typeof(T)}."));
}