using System.Text.Json;
using System.Text.Json.Serialization;

namespace YouTrack.DotNet;

/// <summary>Serializer settings shared by the generated client.</summary>
internal static class YouTrackJson
{
    internal static readonly JsonSerializerOptions Options = Create(discriminating: true);

    /// <summary>Same settings without the discriminating converter, used to avoid recursion.</summary>
    internal static readonly JsonSerializerOptions Fallback = Create(discriminating: false);

    private static JsonSerializerOptions Create(bool discriminating)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        if (discriminating)
        {
            options.Converters.Add(new YouTrackDiscriminatorConverterFactory());
        }

        return options;
    }
}