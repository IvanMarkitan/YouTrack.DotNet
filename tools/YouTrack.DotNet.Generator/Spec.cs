using System.Text.Json;

namespace YouTrack.DotNet.Generator;

internal sealed class Spec
{
    public Spec(JsonDocument document) => Document = document;

    /// <summary>Kept alive because every model keeps a reference into it.</summary>
    public JsonDocument Document { get; }

    public string DefaultBaseUrl { get; set; } = "https://youtrack.example.com/api/";

    public List<SchemaInfo> Schemas { get; } = [];

    public Dictionary<string, SchemaInfo> ByName { get; } = new(StringComparer.Ordinal);

    public List<OperationInfo> Operations { get; } = [];
}

internal sealed class SchemaInfo
{
    public required string Name { get; init; }

    public string? Description { get; init; }

    public string? BaseName { get; init; }

    public List<PropertyInfo> Properties { get; init; } = [];

    public HashSet<string> Required { get; init; } = new(StringComparer.Ordinal);

    public string? DiscriminatorProperty { get; init; }

    public Dictionary<string, string> DiscriminatorMapping { get; init; } = new(StringComparer.Ordinal);

    public List<string> Children { get; } = [];
}

internal sealed class PropertyInfo
{
    public required string JsonName { get; init; }

    public required JsonElement Schema { get; init; }

    public bool Required { get; init; }

    public bool ReadOnly { get; init; }

    public bool Nullable { get; init; }

    public string? Description { get; init; }
}

internal sealed class ParameterInfo
{
    public required string Name { get; init; }

    public required string In { get; init; }

    public bool Required { get; init; }

    public required JsonElement Schema { get; init; }

    public string? Description { get; init; }
}

internal sealed class BodyInfo
{
    public required string ContentType { get; init; }

    public required JsonElement Schema { get; init; }

    public bool IsMultipart => ContentType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase);
}

internal sealed class ResponseInfo
{
    public static ResponseInfo None { get; } = new() { Schema = null };

    public JsonElement? Schema { get; init; }
}

internal sealed class OperationInfo
{
    public required string Path { get; init; }

    public required string Verb { get; init; }

    public string? Summary { get; init; }

    public List<ParameterInfo> PathParameters { get; } = [];

    public List<ParameterInfo> QueryParameters { get; } = [];

    public BodyInfo? Body { get; init; }

    public ResponseInfo Response { get; init; } = ResponseInfo.None;
}

internal static class SpecLoader
{
    private static readonly HashSet<string> Verbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "get", "post", "put", "patch", "delete",
    };

    public static Spec Load(string path)
    {
        var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var spec = new Spec(document);

        spec.DefaultBaseUrl = ReadBaseUrl(root);

        var schemas = root.GetProperty("components").GetProperty("schemas");
        foreach (var entry in schemas.EnumerateObject())
        {
            var schema = ReadSchema(entry.Name, entry.Value);
            spec.Schemas.Add(schema);
            spec.ByName[schema.Name] = schema;
        }

        foreach (var schema in spec.Schemas)
        {
            if (schema.BaseName is not null && spec.ByName.TryGetValue(schema.BaseName, out var parent))
            {
                parent.Children.Add(schema.Name);
            }
        }

        foreach (var entry in root.GetProperty("paths").EnumerateObject())
        {
            ReadPath(spec, entry.Name, entry.Value);
        }

        return spec;
    }

    private static string ReadBaseUrl(JsonElement root)
    {
        if (root.TryGetProperty("servers", out var servers) && servers.GetArrayLength() > 0)
        {
            var url = servers[0].TryGetProperty("url", out var value) ? value.GetString() : null;
            if (!string.IsNullOrWhiteSpace(url))
            {
                return url.EndsWith('/') ? url : url + "/";
            }
        }

        return "https://youtrack.example.com/api/";
    }

    private static SchemaInfo ReadSchema(string name, JsonElement value)
    {
        var required = new HashSet<string>(StringComparer.Ordinal);
        var properties = new List<PropertyInfo>();
        string? baseName = null;

        ReadRequired(value, required);
        ReadProperties(value, required, properties);

        if (value.TryGetProperty("allOf", out var allOf))
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (part.TryGetProperty("$ref", out var reference))
                {
                    baseName ??= RefName(reference.GetString()!);
                    continue;
                }

                ReadRequired(part, required);
                ReadProperties(part, required, properties);
            }
        }

        string? discriminatorProperty = null;
        var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
        if (value.TryGetProperty("discriminator", out var discriminator))
        {
            if (discriminator.TryGetProperty("propertyName", out var propertyName))
            {
                discriminatorProperty = propertyName.GetString();
            }

            if (discriminator.TryGetProperty("mapping", out var entries))
            {
                foreach (var entry in entries.EnumerateObject())
                {
                    if (entry.Value.GetString() is { } target)
                    {
                        mapping[entry.Name] = RefName(target);
                    }
                }
            }
        }

        return new SchemaInfo
        {
            Name = name,
            Description = Text(value, "description"),
            BaseName = baseName,
            DiscriminatorProperty = discriminatorProperty,
            Properties = properties,
            Required = required,
            DiscriminatorMapping = mapping,
        };
    }

    private static void ReadPath(Spec spec, string path, JsonElement item)
    {
        var pathLevel = ReadParameters(item);
        var description = Text(item, "description");

        foreach (var entry in item.EnumerateObject())
        {
            if (!Verbs.Contains(entry.Name))
            {
                continue;
            }

            var operation = entry.Value;
            var merged = Merge(pathLevel, ReadParameters(operation));
            var operationModel = new OperationInfo
            {
                Path = path,
                Verb = entry.Name.ToLowerInvariant(),
                Summary = Naming.Summary(Text(operation, "summary") ?? Text(operation, "description") ?? description),
                Body = ReadBody(operation),
                Response = ReadResponse(operation),
            };

            ReadPathParameters(path, merged, operationModel);
            operationModel.QueryParameters.AddRange(merged.Where(static p => p.In == "query"));

            spec.Operations.Add(operationModel);
        }
    }

    private static void ReadPathParameters(string path, List<ParameterInfo> merged, OperationInfo operation)
    {
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment.Length < 3 || segment[0] != '{' || segment[^1] != '}')
            {
                continue;
            }

            var name = segment[1..^1];
            var parameter = merged.FirstOrDefault(p => p.In == "path" && p.Name == name);
            operation.PathParameters.Add(parameter ?? new ParameterInfo
            {
                Name = name,
                In = "path",
                Required = true,
                Schema = default,
            });
        }
    }

    private static List<ParameterInfo> ReadParameters(JsonElement owner)
    {
        var parameters = new List<ParameterInfo>();
        if (!owner.TryGetProperty("parameters", out var array))
        {
            return parameters;
        }

        foreach (var entry in array.EnumerateArray())
        {
            if (entry.TryGetProperty("$ref", out _))
            {
                continue;
            }

            var name = Text(entry, "name");
            var location = Text(entry, "in");
            if (name is null || location is null)
            {
                continue;
            }

            parameters.Add(new ParameterInfo
            {
                Name = name,
                In = location,
                Required = entry.TryGetProperty("required", out var required) && required.GetBoolean(),
                Schema = entry.TryGetProperty("schema", out var schema) ? schema : default,
                Description = Text(entry, "description"),
            });
        }

        return parameters;
    }

    private static List<ParameterInfo> Merge(List<ParameterInfo> first, List<ParameterInfo> second)
    {
        var merged = new List<ParameterInfo>(first);
        foreach (var parameter in second)
        {
            var index = merged.FindIndex(p => p.In == parameter.In && p.Name == parameter.Name);
            if (index >= 0)
            {
                merged[index] = parameter;
            }
            else
            {
                merged.Add(parameter);
            }
        }

        return merged;
    }

    private static BodyInfo? ReadBody(JsonElement operation)
    {
        if (!operation.TryGetProperty("requestBody", out var requestBody) ||
            !requestBody.TryGetProperty("content", out var content))
        {
            return null;
        }

        if (content.TryGetProperty("application/json", out var json) &&
            json.TryGetProperty("schema", out var schema))
        {
            return new BodyInfo { ContentType = "application/json", Schema = schema };
        }

        var first = content.EnumerateObject().FirstOrDefault();
        return first.Value.TryGetProperty("schema", out var other)
            ? new BodyInfo { ContentType = first.Name, Schema = other }
            : null;
    }

    private static ResponseInfo ReadResponse(JsonElement operation)
    {
        if (!operation.TryGetProperty("responses", out var responses))
        {
            return ResponseInfo.None;
        }

        foreach (var response in responses.EnumerateObject())
        {
            if (response.Name.Length == 0 || response.Name[0] != '2')
            {
                continue;
            }

            if (response.Value.TryGetProperty("content", out var content) &&
                content.TryGetProperty("application/json", out var json) &&
                json.TryGetProperty("schema", out var schema))
            {
                return new ResponseInfo { Schema = schema };
            }
        }

        return ResponseInfo.None;
    }

    private static void ReadRequired(JsonElement owner, HashSet<string> required)
    {
        if (!owner.TryGetProperty("required", out var array))
        {
            return;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (item.GetString() is { } name)
            {
                required.Add(name);
            }
        }
    }

    private static void ReadProperties(JsonElement owner, HashSet<string> required, List<PropertyInfo> target)
    {
        if (!owner.TryGetProperty("properties", out var properties))
        {
            return;
        }

        foreach (var entry in properties.EnumerateObject())
        {
            var schema = entry.Value;
            target.Add(new PropertyInfo
            {
                JsonName = entry.Name,
                Schema = schema,
                Required = required.Contains(entry.Name),
                ReadOnly = schema.TryGetProperty("readOnly", out var readOnly) && readOnly.GetBoolean(),
                Nullable = schema.TryGetProperty("nullable", out var nullable) && nullable.GetBoolean(),
                Description = Text(schema, "description"),
            });
        }
    }

    private static string? Text(JsonElement owner, string property) =>
        owner.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static string RefName(string reference) => reference[(reference.LastIndexOf('/') + 1)..];
}