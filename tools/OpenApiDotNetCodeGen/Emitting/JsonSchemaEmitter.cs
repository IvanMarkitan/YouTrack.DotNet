using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Writes every component schema as a draft 2020-12 JSON Schema file, so a consumer can validate a
/// payload without an OpenAPI-aware tool. The files mirror the model tree: the same folder policy
/// and the same type name, under <c>.schema.json</c>.
/// </summary>
internal sealed class JsonSchemaEmitter
{
    private const string Draft2020 = "https://json-schema.org/draft/2020-12/schema";
    private const string ComponentPrefix = "#/components/schemas/";

    /// <summary>Keywords whose value is one schema, so a <c>$ref</c> inside it is a reference.</summary>
    private static readonly HashSet<string> SchemaKeywords = new(StringComparer.Ordinal)
    {
        "items",
        "additionalItems",
        "contains",
        "additionalProperties",
        "propertyNames",
        "not",
        "if",
        "then",
        "else",
        "unevaluatedItems",
        "unevaluatedProperties",
        "contentSchema",
    };

    /// <summary>Keywords whose value is a list of schemas.</summary>
    private static readonly HashSet<string> SchemaArrayKeywords = new(StringComparer.Ordinal)
    {
        "allOf",
        "anyOf",
        "oneOf",
        "prefixItems",
    };

    /// <summary>Keywords whose value maps a name to a schema; the names are data, not keywords.</summary>
    private static readonly HashSet<string> SchemaMapKeywords = new(StringComparer.Ordinal)
    {
        "properties",
        "patternProperties",
        "$defs",
        "definitions",
        "dependentSchemas",
    };

    private readonly string _directory;
    private readonly List<string>? _warnings;
    private readonly CodeGenSettings _settings;
    private readonly Dictionary<string, Component> _components = new(StringComparer.Ordinal);

    public JsonSchemaEmitter(
        Spec spec,
        string directory,
        List<string>? warnings = null,
        CodeGenSettings? settings = null)
    {
        _directory = Path.GetFullPath(directory);
        _warnings = warnings;
        _settings = settings ?? CodeGenSettings.Default;

        if (!spec.Document.RootElement.TryGetProperty("components", out var components) ||
            components.ValueKind != JsonValueKind.Object ||
            !components.TryGetProperty("schemas", out var schemas) ||
            schemas.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var entry in schemas.EnumerateObject())
        {
            var type = Naming.Pascal(entry.Name);
            var folder = _settings.ModelDomain(type);
            _components[entry.Name] = new Component(
                entry.Value,
                Path.Combine(_directory, folder, type + ".schema.json"));
        }
    }

    /// <summary>Writes every component schema and answers how many files it wrote.</summary>
    public int Emit()
    {
        foreach (var (_, component) in _components)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(component.File)!);
            File.WriteAllText(
                component.File,
                SpecDocumentWriter.Render(Root(component), crlf: true));
        }

        return _components.Count;
    }

    /// <summary>The file body: the draft the file declares, then the schema itself.</summary>
    private JsonNode Root(Component component)
    {
        var body = Translate(component.Shape, component.File);
        if (body is not JsonObject schema)
        {
            // A boolean schema cannot carry keywords, so true is the empty schema and false is one
            // that admits nothing.
            return body?.GetValueKind() == JsonValueKind.False
                ? Header(new JsonObject { ["not"] = new JsonObject() })
                : Header(new JsonObject());
        }

        return Header(schema);

        static JsonObject Header(JsonObject schema)
        {
            var root = new JsonObject { ["$schema"] = Draft2020 };
            foreach (var (key, value) in schema)
            {
                root[key] = value?.DeepClone();
            }

            return root;
        }
    }

    private JsonNode? Translate(JsonElement node, string currentFile) => node.ValueKind switch
    {
        JsonValueKind.Object => TranslateSchema(node, currentFile),
        JsonValueKind.True => JsonValue.Create(true),
        JsonValueKind.False => JsonValue.Create(false),
        JsonValueKind.Null => null,
        _ => Clone(node),
    };

    private JsonNode? TranslateSchema(JsonElement node, string currentFile)
    {
        var result = new JsonObject();
        var nullable = node.TryGetProperty("nullable", out var nullableValue) &&
            nullableValue.ValueKind == JsonValueKind.True;

        var (minimumConsumed, maximumConsumed) = ExclusiveBounds(node);

        JsonElement? example = null;
        foreach (var property in node.EnumerateObject())
        {
            var name = property.Name;
            switch (name)
            {
                case "nullable":
                case "discriminator":
                case "xml":
                case "externalDocs":
                    continue;
                case "example":
                    example = property.Value;
                    continue;
                case "$ref":
                    if (property.Value.ValueKind != JsonValueKind.String ||
                        Rewrite(property.Value.GetString()!, currentFile) is not { } target)
                    {
                        // A pointer no emitted file holds; anything is safer than a dangling ref.
                        return new JsonObject();
                    }

                    result["$ref"] = target;
                    continue;
                case "exclusiveMinimum":
                case "exclusiveMaximum":
                    if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        var bound = name == "exclusiveMinimum" ? "minimum" : "maximum";
                        if (property.Value.ValueKind == JsonValueKind.True &&
                            node.TryGetProperty(bound, out var limit))
                        {
                            result[name] = Clone(limit);
                        }

                        continue;
                    }

                    result[name] = Clone(property.Value);
                    continue;
                case "minimum" when minimumConsumed:
                case "maximum" when maximumConsumed:
                    continue;
            }

            if (SchemaKeywords.Contains(name))
            {
                result[name] = Translate(property.Value, currentFile);
            }
            else if (SchemaArrayKeywords.Contains(name))
            {
                result[name] = TranslateSchemas(property.Value, currentFile);
            }
            else if (SchemaMapKeywords.Contains(name))
            {
                result[name] = TranslateSchemaMap(property.Value, currentFile);
            }
            else if (name.StartsWith("x-", StringComparison.Ordinal))
            {
                // A vendor extension is opaque, but a pointer inside it still names a component, so
                // rewriting it keeps the file readable by the tools that wrote the extension.
                result[name] = TranslateExtension(property.Value, currentFile);
            }
            else
            {
                // A literal value — enum, default, description — is data, so a "$ref" inside it
                // is text rather than a reference.
                result[name] = Clone(property.Value);
            }
        }

        if (example is { } value)
        {
            if (result["examples"] is not JsonArray examples)
            {
                examples = new JsonArray();
                result["examples"] = examples;
            }

            examples.Add(Clone(value));
        }

        return nullable ? Nullable(result) : result;
    }

    /// <summary>OAS 3.0 writes an exclusive bound as a flag beside the inclusive one.</summary>
    private static (bool Minimum, bool Maximum) ExclusiveBounds(JsonElement node)
    {
        var minimum = node.TryGetProperty("exclusiveMinimum", out var min) &&
            min.ValueKind == JsonValueKind.True &&
            node.TryGetProperty("minimum", out _);
        var maximum = node.TryGetProperty("exclusiveMaximum", out var max) &&
            max.ValueKind == JsonValueKind.True &&
            node.TryGetProperty("maximum", out _);
        return (minimum, maximum);
    }

    /// <summary><c>nullable</c> left the dialect; 2020-12 admits null by type name.</summary>
    private static JsonNode Nullable(JsonObject schema)
    {
        if (schema["type"] is JsonValue type && type.TryGetValue<string>(out var name))
        {
            schema["type"] = new JsonArray(name, "null");
            return schema;
        }

        if (schema["type"] is JsonArray types)
        {
            if (!types.Any(static item =>
                item is JsonValue value &&
                value.TryGetValue<string>(out var name) &&
                name == "null"))
            {
                types.Add("null");
            }

            return schema;
        }

        return new JsonObject
        {
            ["anyOf"] = new JsonArray(schema, new JsonObject { ["type"] = "null" }),
        };
    }

    private JsonArray TranslateSchemas(JsonElement node, string currentFile)
    {
        var result = new JsonArray();
        if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
            {
                result.Add(Translate(item, currentFile));
            }
        }

        return result;
    }

    private JsonObject TranslateSchemaMap(JsonElement node, string currentFile)
    {
        var result = new JsonObject();
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in node.EnumerateObject())
            {
                result[entry.Name] = Translate(entry.Value, currentFile);
            }
        }

        return result;
    }

    /// <summary>A vendor extension's value: copied as written, except for the pointers it holds.</summary>
    private JsonNode? TranslateExtension(JsonElement node, string currentFile) => node.ValueKind switch
    {
        JsonValueKind.Object => TranslateExtensionObject(node, currentFile),
        JsonValueKind.Array => TranslateExtensionArray(node, currentFile),
        _ => Clone(node),
    };

    private JsonObject TranslateExtensionObject(JsonElement node, string currentFile)
    {
        var result = new JsonObject();
        foreach (var property in node.EnumerateObject())
        {
            if (property.Name == "$ref" && property.Value.ValueKind == JsonValueKind.String)
            {
                var reference = property.Value.GetString()!;
                // An extension may name something no file holds; there it keeps the text it wrote.
                result["$ref"] = Resolve(reference, currentFile) ?? reference;
                continue;
            }

            result[property.Name] = TranslateExtension(property.Value, currentFile);
        }

        return result;
    }

    private JsonArray TranslateExtensionArray(JsonElement node, string currentFile)
    {
        var result = new JsonArray();
        foreach (var item in node.EnumerateArray())
        {
            result.Add(TranslateExtension(item, currentFile));
        }

        return result;
    }

    /// <summary>
    /// A component reference becomes the path of its file, a pointer into its <c>$defs</c> adds the
    /// fragment, and a schema naming itself stays in the file. A pointer that names no component
    /// the run wrote is reported instead of being left dangling.
    /// </summary>
    private string? Rewrite(string reference, string currentFile)
    {
        if (Resolve(reference, currentFile) is { } target)
        {
            return target;
        }

        _warnings?.Add($"schema $ref '{reference}' names no component schema; written as {{}}.");
        return null;
    }

    private string? Resolve(string reference, string currentFile)
    {
        if (!reference.StartsWith(ComponentPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = reference[ComponentPrefix.Length..];
        var slash = rest.IndexOf('/');
        var name = (slash < 0 ? rest : rest[..slash])
            .Replace("~1", "/", StringComparison.Ordinal)
            .Replace("~0", "~", StringComparison.Ordinal);
        var fragment = slash < 0 ? string.Empty : rest[slash..];

        if (!_components.TryGetValue(name, out var target))
        {
            return null;
        }

        if (string.Equals(target.File, currentFile, StringComparison.OrdinalIgnoreCase))
        {
            return fragment.Length == 0 ? "#" : "#" + fragment;
        }

        var relative = Path.GetRelativePath(Path.GetDirectoryName(currentFile)!, target.File)
            .Replace('\\', '/');
        return fragment.Length == 0 ? relative : relative + "#" + fragment;
    }

    private static JsonNode? Clone(JsonElement node) => JsonNode.Parse(node.GetRawText());

    private sealed record Component(JsonElement Shape, string File);
}