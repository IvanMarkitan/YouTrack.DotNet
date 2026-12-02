using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace YouTrack.DotNet.Generator;

internal sealed class Spec
{
    /// <summary>Used when the document carries no absolute <c>servers[0].url</c>.</summary>
    public const string FallbackBaseUrl = "https://youtrack.example.com/api/";

    public Spec(JsonDocument document) => Document = document;

    /// <summary>Kept alive because every model keeps a reference into it.</summary>
    public JsonDocument Document { get; }

    public string DefaultBaseUrl { get; set; } = FallbackBaseUrl;

    /// <summary>References that name no component schema, so the emitter had to fall back.</summary>
    public HashSet<string> UntypedReferences { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The C# type a reference names, or <see langword="null"/> when it does not point at an
    /// existing component schema. The caller then falls back to <c>JsonElement</c>; the reference is
    /// remembered so the run can report it instead of emitting a type that does not exist.
    /// </summary>
    public string? TypeNameOf(string reference)
    {
        const string prefix = "#/components/schemas/";
        if (reference.StartsWith(prefix, StringComparison.Ordinal))
        {
            var name = reference[prefix.Length..]
                .Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);
            if (ByName.ContainsKey(name))
            {
                return Naming.Pascal(name);
            }
        }

        UntypedReferences.Add(reference);
        return null;
    }

    public List<SchemaInfo> Schemas { get; } = [];

    public Dictionary<string, SchemaInfo> ByName { get; } = new(StringComparer.Ordinal);

    public List<OperationInfo> Operations { get; } = [];
}

internal sealed class SchemaInfo
{
    public required string Name { get; init; }

    public string? Description { get; init; }

    public string? BaseName { get; init; }

    /// <summary>The reference the base type came from, kept so a non-schema target can be reported.</summary>
    public string? BaseReference { get; init; }

    /// <summary>Further <c>allOf</c> bases, whose properties are copied in for single inheritance.</summary>
    public List<string> ExtraBaseReferences { get; init; } = [];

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

    /// <summary>The media type of a parameter described with <c>content</c>.</summary>
    public string? ContentType { get; init; }

    /// <summary>How the value is serialized; defaults to the location's usual style.</summary>
    public string Style { get; init; } = "form";

    public bool Explode { get; init; }

    public bool AllowReserved { get; init; }
}

internal sealed class BodyInfo
{
    public required string ContentType { get; init; }

    public required JsonElement Schema { get; init; }

    public BodyKind Kind => MediaTypes.KindOf(ContentType);

    public bool IsMultipart => Kind == BodyKind.Multipart;
}

internal sealed class ResponseInfo
{
    public static ResponseInfo None { get; } = new() { Schema = null };

    public JsonElement? Schema { get; init; }

    /// <summary>The representation the response carries; JSON when the document does not say.</summary>
    public string ContentType { get; init; } = "application/json";
}

internal sealed class OperationInfo
{
    public required string Path { get; init; }

    /// <summary>The fixed method key (<c>get</c>), or the key from <c>additionalOperations</c>.</summary>
    public required string Verb { get; init; }

    public string? Summary { get; init; }

    public List<ParameterInfo> PathParameters { get; } = [];

    public List<ParameterInfo> QueryParameters { get; } = [];

    public List<ParameterInfo> HeaderParameters { get; } = [];

    public List<ParameterInfo> CookieParameters { get; } = [];

    /// <summary>The single 3.2 <c>querystring</c> parameter, which replaces individual query parameters.</summary>
    public ParameterInfo? QueryStringParameter { get; set; }

    public BodyInfo? Body { get; init; }

    public ResponseInfo Response { get; init; } = ResponseInfo.None;
}

internal static class SpecLoader
{
    private static readonly HashSet<string> VerbSet = new(StringComparer.OrdinalIgnoreCase)
    {
        "get", "put", "post", "delete", "options", "head", "patch", "trace", "query",
    };

    /// <summary>The operation keys a path item may hold.</summary>
    internal static IReadOnlySet<string> Verbs => VerbSet;

    public static Spec Load(string path) =>
        Load(JsonDocument.Parse(SpecDocument.Load(path).ToJsonString()));

    public static Spec Load(JsonDocument document)
    {
        var root = document.RootElement;
        var spec = new Spec(document);

        spec.DefaultBaseUrl = ReadBaseUrl(root);

        if (root.TryGetProperty("components", out var components) &&
            components.TryGetProperty("schemas", out var schemas))
        {
            foreach (var entry in schemas.EnumerateObject())
            {
                var schema = ReadSchema(entry.Name, entry.Value);
                spec.Schemas.Add(schema);
                spec.ByName[schema.Name] = schema;
            }
        }

        foreach (var schema in spec.Schemas)
        {
            if (schema.BaseName is not null && spec.ByName.TryGetValue(schema.BaseName, out var parent))
            {
                parent.Children.Add(schema.Name);
            }
        }

        // C# has single inheritance, so properties of any further allOf base become own members.
        foreach (var schema in spec.Schemas)
        {
            foreach (var reference in schema.ExtraBaseReferences)
            {
                CopyExtraBaseProperties(
                    spec,
                    schema,
                    RefName(reference),
                    new HashSet<string>(StringComparer.Ordinal));
            }
        }

        if (root.TryGetProperty("paths", out var paths))
        {
            foreach (var entry in paths.EnumerateObject())
            {
                ReadPath(spec, entry.Name, entry.Value, root);
            }
        }

        return spec;
    }

    private static string ReadBaseUrl(JsonElement root)
    {
        if (!root.TryGetProperty("servers", out var servers) ||
            servers.ValueKind != JsonValueKind.Array ||
            servers.GetArrayLength() == 0 ||
            servers[0].ValueKind != JsonValueKind.Object ||
            !servers[0].TryGetProperty("url", out var value) ||
            value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { } url ||
            string.IsNullOrWhiteSpace(url))
        {
            return Spec.FallbackBaseUrl;
        }

        url = SubstituteServerVariables(url, servers[0]);

        if (Uri.TryCreate(url, UriKind.Absolute, out _))
        {
            return url.EndsWith('/') ? url : url + "/";
        }

        // A relative server URL is resolved against the document's base URI: $self when it is
        // absolute, otherwise the retrieval URI, which a local file cannot supply.
        if (Text(root, "$self") is { } self &&
            Uri.TryCreate(self, UriKind.Absolute, out var documentUri) &&
            Uri.TryCreate(documentUri, url, out var resolved) &&
            resolved.IsAbsoluteUri)
        {
            var text = resolved.ToString();
            return text.EndsWith('/') ? text : text + "/";
        }

        return Spec.FallbackBaseUrl;
    }

    internal static string SubstituteServerVariables(string url, JsonElement server)
    {
        if (!server.TryGetProperty("variables", out var variables) ||
            variables.ValueKind != JsonValueKind.Object)
        {
            return url;
        }

        foreach (var variable in variables.EnumerateObject())
        {
            if (variable.Value.ValueKind == JsonValueKind.Object &&
                variable.Value.TryGetProperty("default", out var fallback) &&
                fallback.ValueKind == JsonValueKind.String &&
                fallback.GetString() is { } replacement)
            {
                url = url.Replace("{" + variable.Name + "}", replacement, StringComparison.Ordinal);
            }
        }

        return url;
    }

    private static SchemaInfo ReadSchema(string name, JsonElement value)
    {
        var required = new HashSet<string>(StringComparer.Ordinal);
        var properties = new List<PropertyInfo>();
        string? baseName = null;
        string? baseReference = null;
        var extraBaseReferences = new List<string>();

        // 3.1 allows a boolean schema (true/false) where a schema object is expected.
        if (value.ValueKind != JsonValueKind.Object)
        {
            return new SchemaInfo { Name = name };
        }

        ReadRequired(value, required);
        ReadProperties(value, required, properties);

        // 3.1 allows $ref beside other keywords; 3.0 required wrapping it in allOf.
        if (value.TryGetProperty("$ref", out var ownReference) &&
            ownReference.ValueKind == JsonValueKind.String &&
            ownReference.GetString() is { } ownTarget)
        {
            baseReference = ownTarget;
            baseName = RefName(ownTarget);
        }

        if (value.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (part.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (part.TryGetProperty("$ref", out var reference) &&
                    reference.ValueKind == JsonValueKind.String)
                {
                    var composed = reference.GetString()!;
                    if (baseReference is null)
                    {
                        baseReference = composed;
                        baseName = RefName(composed);
                    }
                    else if (composed != baseReference && !extraBaseReferences.Contains(composed))
                    {
                        extraBaseReferences.Add(composed);
                    }

                    continue;
                }

                ReadRequired(part, required);
                ReadProperties(part, required, properties);
            }
        }

        string? discriminatorProperty = null;
        var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
        if (value.TryGetProperty("discriminator", out var discriminator) &&
            discriminator.ValueKind == JsonValueKind.Object)
        {
            if (discriminator.TryGetProperty("propertyName", out var propertyName) &&
                propertyName.ValueKind == JsonValueKind.String)
            {
                discriminatorProperty = propertyName.GetString();
            }

            if (discriminator.TryGetProperty("mapping", out var entries) &&
                entries.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in entries.EnumerateObject())
                {
                    if (entry.Value.ValueKind == JsonValueKind.String &&
                        entry.Value.GetString() is { } target)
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
            BaseReference = baseReference,
            ExtraBaseReferences = extraBaseReferences,
            DiscriminatorProperty = discriminatorProperty,
            Properties = properties,
            Required = required,
            DiscriminatorMapping = mapping,
        };
    }

    private static void CopyExtraBaseProperties(
        Spec spec,
        SchemaInfo target,
        string baseName,
        HashSet<string> visited)
    {
        if (!visited.Add(baseName) || !spec.ByName.TryGetValue(baseName, out var source))
        {
            return;
        }

        if (source.BaseName is not null)
        {
            CopyExtraBaseProperties(spec, target, source.BaseName, visited);
        }

        foreach (var reference in source.ExtraBaseReferences)
        {
            CopyExtraBaseProperties(spec, target, RefName(reference), visited);
        }

        foreach (var property in source.Properties)
        {
            if (!target.Properties.Any(existing => existing.JsonName == property.JsonName))
            {
                target.Properties.Add(property);
            }
        }
    }

    private static void ReadPath(Spec spec, string path, JsonElement item, JsonElement root)
    {
        item = ResolvePathItem(item, root);
        if (item.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var pathLevel = ReadParameters(item, root);
        var description = Text(item, "description");

        foreach (var entry in item.EnumerateObject())
        {
            if (Verbs.Contains(entry.Name))
            {
                ReadOperation(
                    spec,
                    entry.Value,
                    entry.Name.ToLowerInvariant(),
                    path,
                    pathLevel,
                    description,
                    root);
            }
        }

        // 3.2 lets a path item carry methods that have no fixed field. The key is the method as
        // it is sent, so "COPY" stays "COPY" instead of being lowercased.
        if (item.TryGetProperty("additionalOperations", out var additional) &&
            additional.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in additional.EnumerateObject())
            {
                if (!Verbs.Contains(entry.Name))
                {
                    ReadOperation(spec, entry.Value, entry.Name, path, pathLevel, description, root);
                }
            }
        }
    }

    private static void ReadOperation(
        Spec spec,
        JsonElement operation,
        string verb,
        string path,
        List<ParameterInfo> pathLevel,
        string? pathDescription,
        JsonElement root)
    {
        if (operation.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var merged = Merge(pathLevel, ReadParameters(operation, root));
        var model = new OperationInfo
        {
            Path = path,
            Verb = verb,
            Summary = Naming.Summary(
                Text(operation, "summary") ?? Text(operation, "description") ?? pathDescription),
            Body = ReadBody(operation, root),
            Response = ReadResponse(operation, root),
        };

        ReadPathParameters(path, merged, model);
        model.QueryParameters.AddRange(merged.Where(static p => p.In == "query"));
        model.HeaderParameters.AddRange(merged.Where(static p => p.In == "header" && !IsReservedHeader(p.Name)));
        model.CookieParameters.AddRange(merged.Where(static p => p.In == "cookie"));
        model.QueryStringParameter = merged.FirstOrDefault(static p => p.In == "querystring");

        spec.Operations.Add(model);
    }

    /// <summary>
    /// The specification says these header parameters are ignored: the transport sets them.
    /// </summary>
    private static bool IsReservedHeader(string name) =>
        name.Equals("Accept", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Authorization", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Follows a Path Item Object's <c>$ref</c>. Local fields win over the referenced ones, which
    /// the specification leaves undefined; choosing the local value keeps the document's voice.
    /// </summary>
    private static JsonElement ResolvePathItem(JsonElement item, JsonElement root)
    {
        var current = item;
        for (var depth = 0; depth < 8; depth++)
        {
            if (current.ValueKind != JsonValueKind.Object ||
                !current.TryGetProperty("$ref", out var reference) ||
                reference.ValueKind != JsonValueKind.String ||
                reference.GetString() is not { } pointer ||
                JsonPointers.Resolve(root, pointer) is not { ValueKind: JsonValueKind.Object } target)
            {
                return current;
            }

            var merged = new JsonObject();
            foreach (var property in target.EnumerateObject())
            {
                merged[property.Name] = JsonNode.Parse(property.Value.GetRawText());
            }

            foreach (var property in current.EnumerateObject())
            {
                if (property.Name != "$ref")
                {
                    merged[property.Name] = JsonNode.Parse(property.Value.GetRawText());
                }
            }

            using var document = JsonDocument.Parse(merged.ToJsonString());
            current = document.RootElement.Clone();
        }

        return current;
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
                Style = "simple",
            });
        }
    }

    private static List<ParameterInfo> ReadParameters(JsonElement owner, JsonElement root)
    {
        var parameters = new List<ParameterInfo>();
        if (owner.ValueKind != JsonValueKind.Object ||
            !owner.TryGetProperty("parameters", out var array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            return parameters;
        }

        foreach (var raw in array.EnumerateArray())
        {
            var entry = Resolve(raw, root);
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var name = Text(entry, "name");
            var location = Text(entry, "in");
            if (name is null || location is null)
            {
                continue;
            }

            JsonElement schema;
            string? contentType = null;
            if (entry.TryGetProperty("schema", out var declared))
            {
                schema = declared;
            }
            else if (entry.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.Object)
            {
                var selected = SelectMedia(content, root);
                schema = selected?.Schema ?? default;
                contentType = selected?.MediaType;
            }
            else
            {
                schema = default;
            }

            var style = Text(entry, "style") ?? DefaultStyle(location);
            var explode = entry.TryGetProperty("explode", out var explodeValue) &&
                explodeValue.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? explodeValue.GetBoolean()
                    : style is "form" or "cookie";

            parameters.Add(new ParameterInfo
            {
                Name = name,
                In = location,
                Required = entry.TryGetProperty("required", out var required) &&
                    required.ValueKind == JsonValueKind.True,
                Schema = schema,
                Description = Text(entry, "description"),
                ContentType = contentType,
                Style = style,
                Explode = explode,
                AllowReserved = entry.TryGetProperty("allowReserved", out var reserved) &&
                    reserved.ValueKind == JsonValueKind.True,
            });
        }

        return parameters;
    }

    /// <summary>
    /// Follows a local <c>$ref</c> such as <c>#/components/parameters/Page</c>. Only the positions
    /// whose contents are inlined — parameters, request bodies and responses — go through here;
    /// schema refs must stay refs, because they become the generated type names.
    /// </summary>
    private static JsonElement Resolve(JsonElement element, JsonElement root)
    {
        for (var depth = 0; depth < 8; depth++)
        {
            if (element.ValueKind != JsonValueKind.Object ||
                !element.TryGetProperty("$ref", out var reference) ||
                reference.ValueKind != JsonValueKind.String ||
                reference.GetString() is not { } pointer ||
                JsonPointers.Resolve(root, pointer) is not { } target)
            {
                return element;
            }

            element = target;
        }

        return element;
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

    private static BodyInfo? ReadBody(JsonElement operation, JsonElement root)
    {
        if (!operation.TryGetProperty("requestBody", out var rawBody))
        {
            return null;
        }

        var requestBody = Resolve(rawBody, root);
        if (requestBody.ValueKind != JsonValueKind.Object ||
            !requestBody.TryGetProperty("content", out var content) ||
            content.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return SelectMedia(content, root) is { } selected
            ? new BodyInfo { ContentType = selected.MediaType, Schema = selected.Schema }
            : null;
    }

    private static ResponseInfo ReadResponse(JsonElement operation, JsonElement root)
    {
        if (!operation.TryGetProperty("responses", out var responses) ||
            responses.ValueKind != JsonValueKind.Object)
        {
            return ResponseInfo.None;
        }

        JsonElement? exact = null;
        var exactCode = int.MaxValue;
        JsonElement? range = null;
        JsonElement? fallback = null;

        foreach (var entry in responses.EnumerateObject())
        {
            if (entry.Name == "default")
            {
                fallback = entry.Value;
            }
            else if (int.TryParse(entry.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var code) &&
                code is >= 200 and <= 299)
            {
                if (code < exactCode)
                {
                    exactCode = code;
                    exact = entry.Value;
                }
            }
            else if (entry.Name.Equals("2XX", StringComparison.OrdinalIgnoreCase))
            {
                range = entry.Value;
            }
        }

        if ((exact ?? range ?? fallback) is not { } raw)
        {
            return ResponseInfo.None;
        }

        var response = Resolve(raw, root);
        if (response.ValueKind != JsonValueKind.Object ||
            !response.TryGetProperty("content", out var content) ||
            content.ValueKind != JsonValueKind.Object)
        {
            return ResponseInfo.None;
        }

        return SelectMedia(content, root) is { } selected
            ? new ResponseInfo
            {
                Schema = selected.Schema.ValueKind == JsonValueKind.Undefined ? null : selected.Schema,
                ContentType = selected.MediaType,
            }
            : ResponseInfo.None;
    }

    /// <summary>
    /// Picks the representation to read when a content map offers several. JSON wins, then the
    /// structured suffix, a wildcard, form data, multipart, text and binary.
    /// </summary>
    private static (string MediaType, JsonElement Schema)? SelectMedia(
        JsonElement content,
        JsonElement root)
    {
        var entries = new List<(string MediaType, int Rank, bool HasSchema, JsonElement Schema)>();
        foreach (var property in content.EnumerateObject())
        {
            var media = Resolve(property.Value, root);
            if (media.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var schema = media.TryGetProperty("schema", out var declared) ? declared : default;
            entries.Add((
                property.Name,
                MediaTypes.Rank(property.Name),
                schema.ValueKind != JsonValueKind.Undefined,
                schema));
        }

        if (entries.Count == 0)
        {
            return null;
        }

        var ranked = entries
            .OrderBy(static entry => entry.Rank)
            .ThenBy(static entry => entry.MediaType, StringComparer.Ordinal)
            .ToList();

        // A media type with no schema still describes a representation, but one with a schema
        // says more; keep the schema when any representation has one.
        var chosen = ranked.FirstOrDefault(static entry => entry.HasSchema);
        if (chosen.MediaType is null)
        {
            chosen = ranked[0];
        }

        return (chosen.MediaType, chosen.Schema);
    }

    private static string DefaultStyle(string location) => location switch
    {
        "query" => "form",
        "cookie" => "form",
        _ => "simple",
    };

    private static void ReadRequired(JsonElement owner, HashSet<string> required)
    {
        if (owner.ValueKind != JsonValueKind.Object ||
            !owner.TryGetProperty("required", out var array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { } name)
            {
                required.Add(name);
            }
        }
    }

    private static void ReadProperties(JsonElement owner, HashSet<string> required, List<PropertyInfo> target)
    {
        if (owner.ValueKind != JsonValueKind.Object ||
            !owner.TryGetProperty("properties", out var properties) ||
            properties.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var entry in properties.EnumerateObject())
        {
            var schema = entry.Value;
            var isObject = schema.ValueKind == JsonValueKind.Object;
            target.Add(new PropertyInfo
            {
                JsonName = entry.Name,
                Schema = schema,
                Required = required.Contains(entry.Name),
                ReadOnly = isObject && schema.TryGetProperty("readOnly", out var readOnly) &&
                    readOnly.ValueKind == JsonValueKind.True,
                Nullable = isObject &&
                    ((schema.TryGetProperty("nullable", out var nullable) &&
                        nullable.ValueKind == JsonValueKind.True) ||
                        SchemaTypes.AllowsNull(schema)),
                Description = isObject ? Text(schema, "description") : null,
            });
        }
    }

    private static string? Text(JsonElement owner, string property) =>
        owner.ValueKind == JsonValueKind.Object &&
        owner.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static string RefName(string reference) => reference[(reference.LastIndexOf('/') + 1)..];
}