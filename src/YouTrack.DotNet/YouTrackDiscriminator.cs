using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using YouTrack.DotNet.Contracts;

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

internal sealed class YouTrackDiscriminatorConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.GetCustomAttribute<YouTrackDiscriminatorAttribute>(inherit: false) is not null;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(Converter<>).MakeGenericType(typeToConvert),
            typeToConvert.GetCustomAttribute<YouTrackDiscriminatorAttribute>(inherit: false))!;

    private sealed class Converter<T> : JsonConverter<T>
        where T : class
    {
        private readonly string _propertyName;
        private readonly Dictionary<string, Type> _types;
        private readonly Dictionary<Type, string> _values;

        public Converter(YouTrackDiscriminatorAttribute attribute)
        {
            _propertyName = attribute.PropertyName;
            _types = attribute.Types;
            _values = attribute.Types
                .GroupBy(static pair => pair.Value)
                .ToDictionary(static group => group.Key, static group => group.First().Key);
        }

        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var element = document.RootElement;
            var target = typeof(T);

            if (element.ValueKind == JsonValueKind.Object &&
                element.TryGetProperty(_propertyName, out var discriminator) &&
                discriminator.ValueKind == JsonValueKind.String &&
                discriminator.GetString() is { } value &&
                _types.TryGetValue(value, out var mapped))
            {
                target = mapped;
            }

            var settings = target == typeof(T) ? YouTrackJson.Fallback : options;
            return (T?)element.Deserialize(target, settings);
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            var actual = value.GetType();
            var settings = actual == typeof(T) ? YouTrackJson.Fallback : options;
            var element = JsonSerializer.SerializeToElement(value, actual, settings);

            writer.WriteStartObject();
            writer.WriteString(_propertyName, _values.TryGetValue(actual, out var discriminant) ? discriminant : actual.Name);
            foreach (var property in element.EnumerateObject())
            {
                if (!property.NameEquals(_propertyName))
                {
                    property.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }
    }
}