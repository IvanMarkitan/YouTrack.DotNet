using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

internal static class SpecLoader
{
    private static readonly HashSet<string> VerbSet = new(StringComparer.OrdinalIgnoreCase)
    {
        "get", "put", "post", "delete", "options", "head", "patch", "trace", "query",
    };

    /// <summary>The operation keys a path item may hold.</summary>
    internal static IReadOnlySet<string> Verbs => VerbSet;

    /// <summary>
    /// An HTTP method is sent as a token — the <c>tchar</c> set of RFC 9110 — which is the rule
    /// <c>HttpMethod</c> applies in its constructor. A key holding a space, a separator or a
    /// non-ASCII letter is not one, so an operation emitted from it would throw on every call
    /// rather than send anything.
    /// </summary>
    internal static bool IsMethodToken(string method)
    {
        if (method.Length == 0)
        {
            return false;
        }

        foreach (var character in method)
        {
            if (!char.IsAsciiLetterOrDigit(character) && "!#$%&'*+-.^_`|~".IndexOf(character) < 0)
            {
                return false;
            }
        }

        return true;
    }

    public static Spec Load(string path)
    {
        var document = SpecDocument.Load(path);

        // A document split across files reads like a bundle: every external reference is imported
        // beside the components before anything else looks at it.
        SpecReferences.Resolve(document, path);

        return Load(JsonDocument.Parse(document.ToJsonString()));
    }

    public static Spec Load(JsonDocument document, string? fallbackBaseUrl = null)
    {
        var root = document.RootElement;
        var spec = new Spec(document);

        spec.DefaultBaseUrl = ReadBaseUrl(root, fallbackBaseUrl);

        if (root.TryGetProperty("components", out var components) &&
            components.ValueKind == JsonValueKind.Object)
        {
            if (components.TryGetProperty("schemas", out var schemas) &&
                schemas.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in schemas.EnumerateObject())
                {
                    var schema = ReadSchema(entry.Name, entry.Value);
                    spec.Schemas.Add(schema);
                    spec.ByName[schema.Name] = schema;
                }
            }

            if (components.TryGetProperty("securitySchemes", out var schemes) &&
                schemes.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in schemes.EnumerateObject())
                {
                    spec.SecuritySchemes[entry.Name] = ReadSecurityScheme(entry.Name, entry.Value);
                }
            }
        }

        RegisterDefsModels(spec);
        ResolvePointers(spec);

        foreach (var schema in spec.Schemas)
        {
            if (schema.BaseName is not null && spec.ByName.TryGetValue(schema.BaseName, out var parent))
            {
                parent.Children.Add(schema.Name);
            }
        }

        // A union root cannot be a class of its own; only one that a subtype derives from is the
        // base of a hierarchy and keeps it. Everything else becomes JsonElement at every reference.
        foreach (var schema in spec.Schemas)
        {
            schema.MapsToJsonElement = schema.IsUnion && schema.Children.Count == 0;
        }

        // C# has single inheritance, so properties of any further allOf base become own members.
        foreach (var schema in spec.Schemas)
        {
            foreach (var reference in schema.ExtraBaseReferences)
            {
                CopyExtraBaseProperties(
                    spec,
                    schema,
                    reference,
                    new HashSet<string>(StringComparer.Ordinal));
            }
        }

        if (root.TryGetProperty("paths", out var paths) &&
            paths.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in paths.EnumerateObject())
            {
                ReadPath(spec, entry.Name, entry.Value, root);
            }
        }

        // A re-export that lists the same schemas, properties and paths in another order is the same
        // document, so every collection is put in one canonical order before any pass reads it:
        // otherwise the members move about and bury the real change in churn. Ordering here rather
        // than in an emitter keeps the names assigned downstream stable too — a duplicate method
        // suffix and a discriminator value shared by two schemas both used to go to whichever
        // entry came first.
        spec.Operations.Sort(static (left, right) =>
        {
            var byPath = string.CompareOrdinal(left.Path, right.Path);
            return byPath != 0 ? byPath : string.CompareOrdinal(left.Verb, right.Verb);
        });

        // The inline models take names derived from the operation order, so they are registered
        // after that order is fixed and before the model list is sorted.
        RegisterInlineModels(spec);

        // An inline model is read after the first pass, so a base or a mapping target it names is
        // exchanged here too; every earlier pointer was already settled, so the call is a no-op
        // for them.
        ResolvePointers(spec);

        spec.Schemas.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        foreach (var schema in spec.Schemas)
        {
            schema.Properties.Sort(static (left, right) =>
                string.CompareOrdinal(left.JsonName, right.JsonName));
        }

        return spec;
    }

    /// <summary>
    /// A <c>$defs</c> container beside a schema names further schemas the document reaches by
    /// pointer, so each member becomes a model of its own: the <c>Tag</c> under <c>Pet</c>'s
    /// <c>$defs</c> is <c>PetTag</c>, and a <c>$defs</c> inside that member extends the name again.
    /// The walk starts at each component schema root and follows only the members it registers, so a
    /// container under a property, an <c>items</c> or an <c>allOf</c> part, beside an inline body or
    /// response, or at the document root is left unread (GAP-56).
    /// </summary>
    private static void RegisterDefsModels(Spec spec)
    {
        // The walk decides which synthesized name is free, so it runs in a fixed order: a
        // re-export that only moves a schema or a $defs member renames nothing.
        foreach (var component in spec.Schemas
            .OrderBy(static schema => schema.Name, StringComparer.Ordinal)
            .ToList())
        {
            RegisterDefs(
                spec,
                Naming.Pascal(component.Name),
                component.Shape,
                "#/components/schemas/" + Pointer(component.Name));
        }
    }

    private static void RegisterDefs(Spec spec, string owner, JsonElement schema, string pointer)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty("$defs", out var defs) ||
            defs.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var entry in defs.EnumerateObject()
            .OrderBy(static member => member.Name, StringComparer.Ordinal))
        {
            var name = UniqueModelName(spec, owner + Naming.Pascal(entry.Name));
            var model = ReadSchema(name, entry.Value);
            spec.Schemas.Add(model);
            spec.ByName[name] = model;
            spec.ByPointer[$"{pointer}/$defs/{Pointer(entry.Name)}"] = model;
            RegisterDefs(spec, name, entry.Value, $"{pointer}/$defs/{Pointer(entry.Name)}");
        }
    }

    /// <summary>A name as a JSON pointer spells it.</summary>
    private static string Pointer(string name) =>
        name.Replace("~", "~0", StringComparison.Ordinal)
            .Replace("/", "~1", StringComparison.Ordinal);

    /// <summary>
    /// A base or a discriminator target written as a pointer into a <c>$defs</c> container names a
    /// model registered under a name of its own, so the pointer is exchanged for that name before
    /// the lineage passes read <see cref="SchemaInfo.BaseName"/>. Only a model this document
    /// registers is one: a pointer that names nothing, such as an external file or a URL, keeps no
    /// name, because its tail could equal an unrelated local schema and make that class the base, or
    /// give a local subtype the discriminator value written for another document's schema.
    /// </summary>
    private static void ResolvePointers(Spec spec)
    {
        foreach (var schema in spec.Schemas)
        {
            if (schema.BaseReference is { } baseReference)
            {
                schema.BaseName = spec.SchemaOf(baseReference)?.Name;
            }

            foreach (var (value, target) in schema.DiscriminatorMapping.ToList())
            {
                schema.DiscriminatorMapping[value] = spec.SchemaOf(target)?.Name ?? target;
            }
        }
    }

    /// <summary>
    /// Registers an inline object at a request body or a response root as a model of its own, so
    /// the operation names a class instead of <c>JsonElement</c>. Only a schema a class can hold
    /// qualifies — an object written in place with a fixed set of properties — and only under a
    /// JSON representation: a form or multipart body and an array of inline objects keep the shape
    /// they had. The name is the operation's method name without its <c>Async</c> ending, plus the
    /// position, so <c>GET /things</c> names its response model <c>GetThingsResponse</c>.
    /// </summary>
    private static void RegisterInlineModels(Spec spec)
    {
        foreach (var operation in spec.Operations)
        {
            var stem = MethodStem(operation);
            if (operation.Body is { Kind: BodyKind.Json } body)
            {
                body.Model = InlineModelName(spec, body.Schema, stem, "Body");
            }

            if (operation.Response.Schema is { } schema &&
                MediaTypes.KindOf(operation.Response.ContentType, schema) == BodyKind.Json)
            {
                operation.Response.Model = InlineModelName(spec, schema, stem, "Response");
            }
        }
    }

    private static string MethodStem(OperationInfo operation)
    {
        const string ending = "Async";
        var method = OperationPlan.BuildMethodName(operation);
        return method.EndsWith(ending, StringComparison.Ordinal) ? method[..^ending.Length] : method;
    }

    /// <summary>
    /// The name an inline schema is registered under, or <see langword="null"/> when it is not one
    /// a model can carry: a reference it writes itself, or one its first <c>allOf</c> part names,
    /// already has a model, and a union, a free-form object or a scalar has no member a class could
    /// hold.
    /// </summary>
    private static string? InlineModelName(Spec spec, JsonElement schema, string stem, string position)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            SchemaTypes.Reference(schema) is not null ||
            SchemaTypes.IsUnion(schema) ||
            SchemaTypes.Name(schema) is not (null or "object") ||
            !schema.TryGetProperty("properties", out var properties) ||
            properties.ValueKind != JsonValueKind.Object ||
            !properties.EnumerateObject().Any())
        {
            return null;
        }

        var name = UniqueModelName(spec, stem + position);
        var model = ReadSchema(name, schema);
        spec.Schemas.Add(model);
        spec.ByName[name] = model;
        return name;
    }

    /// <summary>
    /// A synthesized name shares the namespace of the component models, so a document that already
    /// has a schema by that name keeps it and the inline one takes a numeric suffix, the way two
    /// operations that would share a method name do.
    /// </summary>
    private static string UniqueModelName(Spec spec, string stem)
    {
        var used = new HashSet<string>(
            spec.Schemas.Select(static schema => Naming.Pascal(schema.Name)),
            StringComparer.Ordinal);
        var candidate = stem;
        for (var suffix = 2; !used.Add(candidate); suffix++)
        {
            candidate = stem + suffix.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    private static string? ReadBaseUrl(JsonElement root, string? fallbackBaseUrl)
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
            return fallbackBaseUrl;
        }

        url = SubstituteServerVariables(url, servers[0]);

        // A variable with no string default leaves a hole no caller can fill.
        if (url.IndexOf('{') >= 0 || url.IndexOf('}') >= 0)
        {
            return fallbackBaseUrl;
        }

        // The client sends HTTP, so only http and https are usable: anything else, including the
        // file:// URI Windows parses "//host/path" into, is resolved like a relative reference.
        if (IsHttpUrl(url, out _))
        {
            return AsBaseUrl(url);
        }

        // A relative server URL is resolved against the document's base URI: $self when it is
        // absolute, otherwise the retrieval URI, which a local file cannot supply.
        if (Text(root, "$self") is { } self &&
            Uri.TryCreate(self, UriKind.Absolute, out var documentUri) &&
            Uri.TryCreate(documentUri, url, out var resolved) &&
            IsHttp(resolved))
        {
            return AsBaseUrl(resolved.ToString());
        }

        return fallbackBaseUrl;
    }

    /// <summary>
    /// The base URL a caller can combine with an operation path: the trailing slash belongs to the
    /// path, and a query or fragment has nowhere to go once a path is appended, so both are dropped.
    /// </summary>
    private static string AsBaseUrl(string url)
    {
        var cut = url.IndexOfAny('?', '#');
        var path = cut < 0 ? url : url[..cut];
        return path.EndsWith('/') ? path : path + "/";
    }

    internal static bool IsHttpUrl(string url, out Uri? absolute) =>
        Uri.TryCreate(url, UriKind.Absolute, out absolute) && IsHttp(absolute);

    internal static bool IsHttp(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;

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
        string? baseReference = null;
        var extraBaseReferences = new List<string>();

        // From 3.1 on a boolean schema (true/false) is a schema in its own right, and neither value
        // names a member a class could hold: `true` admits every JSON value and `false` admits
        // none. A class written for either would be empty, so the reference is typed as raw JSON
        // the way a property holding the same boolean already is (SpecLint warns about `false`).
        if (value.ValueKind != JsonValueKind.Object)
        {
            return new SchemaInfo { Name = name, Shape = value, IsScalarRoot = true };
        }

        ReadRequired(value, required);
        ReadProperties(value, required, properties);

        // 3.1 allows $ref beside other keywords; 3.0 required wrapping it in allOf.
        if (value.TryGetProperty("$ref", out var ownReference) &&
            ownReference.ValueKind == JsonValueKind.String &&
            ownReference.GetString() is { } ownTarget)
        {
            baseReference = ownTarget;
        }

        if (value.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                ReadAllOfPart(part, ref baseReference, extraBaseReferences, required, properties);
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
                        // The target stays the pointer it was written as: a $defs member becomes
                        // a model under a name of its own, so the name is settled once every
                        // model is registered (ResolvePointers).
                        mapping[entry.Name] = target;
                    }
                }
            }
        }

        var isUnion = SchemaTypes.IsUnion(value);

        // A root that declares one scalar shape carries no member a class could hold, and a JSON
        // string cannot deserialize into an empty class; a root enum with no type is just as
        // scalar. The shape is what a reference is typed and remarked from instead.
        //
        // A map is the same case for another shape: `additionalProperties` names its members,
        // so a class with no property would drop every one of them on the way in and out.
        var scalarName = SchemaTypes.Name(value);
        var mapRoot = properties.Count == 0 &&
            baseReference is null &&
            extraBaseReferences.Count == 0 &&
            discriminatorProperty is null &&
            !isUnion &&
            scalarName is null or "object" &&
            value.TryGetProperty("additionalProperties", out var additional) &&
            (additional.ValueKind == JsonValueKind.Object || additional.ValueKind == JsonValueKind.True);
        var scalarRoot = mapRoot ||
            (properties.Count == 0 &&
                baseReference is null &&
                extraBaseReferences.Count == 0 &&
                discriminatorProperty is null &&
                !isUnion &&
                (scalarName is "string" or "integer" or "number" or "boolean" or "array" ||
                    (scalarName is null &&
                        value.TryGetProperty("enum", out var rootEnum) &&
                        rootEnum.ValueKind == JsonValueKind.Array)));

        return new SchemaInfo
        {
            Name = name,
            IsUnion = isUnion,
            IsScalarRoot = scalarRoot,
            ReadOnly = value.TryGetProperty("readOnly", out var readOnly) &&
                readOnly.ValueKind == JsonValueKind.True,
            Deprecated = value.TryGetProperty("deprecated", out var deprecated) &&
                deprecated.ValueKind == JsonValueKind.True,
            Shape = value,
            Description = Text(value, "description"),
            // Settled by ResolvePointers once every model is registered: a reference's tail is
            // not a model name when it names another document's schema.
            BaseName = null,
            BaseReference = baseReference,
            ExtraBaseReferences = extraBaseReferences,
            DiscriminatorProperty = discriminatorProperty,
            Properties = properties,
            Required = required,
            DiscriminatorMapping = mapping,
        };
    }

    /// <summary>
    /// Reads one <c>allOf</c> part as a schema in its own right: its keywords apply alongside the
    /// reference it carries, and a part composed by an <c>allOf</c> of its own contributes that
    /// base too, which is the shape the <c>$ref</c>-sibling wrap produces.
    /// </summary>
    private static void ReadAllOfPart(
        JsonElement part,
        ref string? baseReference,
        List<string> extraBaseReferences,
        HashSet<string> required,
        List<PropertyInfo> properties)
    {
        if (part.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        ReadRequired(part, required);
        ReadProperties(part, required, properties);

        if (part.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String &&
            reference.GetString() is { } composed)
        {
            if (baseReference is null)
            {
                baseReference = composed;
            }
            else if (composed != baseReference && !extraBaseReferences.Contains(composed))
            {
                extraBaseReferences.Add(composed);
            }
        }

        if (part.TryGetProperty("allOf", out var nested) && nested.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in nested.EnumerateArray())
            {
                ReadAllOfPart(entry, ref baseReference, extraBaseReferences, required, properties);
            }
        }
    }

    private static void CopyExtraBaseProperties(
        Spec spec,
        SchemaInfo target,
        string reference,
        HashSet<string> visited)
    {
        // The reference itself keys the walk: two $defs members can share a name, so the tail
        // alone would stop a copy that names a different schema.
        if (!visited.Add(reference))
        {
            return;
        }

        // The lookup a type position makes, so a further base that names no component schema is
        // reported as untyped instead of dropping the properties it asked to inherit.
        if (spec.SchemaOf(reference) is not { } source)
        {
            spec.TypeNameOf(reference);
            return;
        }

        if (source.BaseReference is not null)
        {
            CopyExtraBaseProperties(spec, target, source.BaseReference, visited);
        }

        foreach (var inherited in source.ExtraBaseReferences)
        {
            CopyExtraBaseProperties(spec, target, inherited, visited);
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
            Deprecated = operation.TryGetProperty("deprecated", out var deprecated) &&
                deprecated.ValueKind == JsonValueKind.True,
            Body = ReadBody(operation, root),
            Response = ReadResponse(operation, root),
            Security = ReadSecurity(operation, root),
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
    /// the specification leaves undefined; choosing the local value keeps the document's voice. A
    /// chain is as long as the document has distinct pointers, so the walk is bounded by a pointer
    /// it has already followed rather than by a hop count; lint reports both a cycle and a target
    /// that is not an object, so stopping there is a reporting step rather than a silent one.
    /// </summary>
    private static JsonElement ResolvePathItem(JsonElement item, JsonElement root)
    {
        var current = item;
        var followed = new HashSet<string>(StringComparer.Ordinal);
        while (
            current.ValueKind == JsonValueKind.Object &&
            current.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String &&
            reference.GetString() is { } pointer &&
            followed.Add(pointer) &&
            JsonPointers.Resolve(root, pointer) is { ValueKind: JsonValueKind.Object } target)
        {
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
                schema = ResolveShape(declared, root);
            }
            else if (entry.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.Object)
            {
                var selected = SelectMedia(content, root);
                schema = selected is { } media ? ResolveShape(media.Schema, root) : default;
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
                Nullable = SchemaTypes.Nullable(schema),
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
    /// Follows a parameter schema's <c>$ref</c> — or the one the sibling wrap moved into
    /// <c>allOf[0]</c> — to the component schema it names. A parameter is
    /// typed, defaulted and serialized from its schema's shape and never from a type name, so the
    /// target is what matters here; unlike a property, a schema ref does not become a type name.
    /// A reference to anything but a single-shape component schema stays as written, so the
    /// emitter can carry the value as <c>JsonElement</c> — reported when the reference names
    /// nothing at all, and silent when it names a union, which no class can represent either.
    /// </summary>
    private static JsonElement ResolveShape(JsonElement schema, JsonElement root)
    {
        for (var depth = 0; depth < 8; depth++)
        {
            if (schema.ValueKind != JsonValueKind.Object ||
                SchemaTypes.Reference(schema) is not { } pointer ||
                !pointer.StartsWith("#/components/schemas/", StringComparison.Ordinal) ||
                JsonPointers.Resolve(root, pointer) is not { } target ||
                SchemaTypes.IsUnion(target))
            {
                return schema;
            }

            schema = target;
        }

        return schema;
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
        if (response.ValueKind != JsonValueKind.Object)
        {
            return ResponseInfo.None;
        }

        // A header the selected response declares reaches the caller, so even a response without
        // a body needs a carrier; the map is read for emptiness alone, since its values are
        // handed over as the wire strings the server sent.
        var hasHeaders =
            response.TryGetProperty("headers", out var headers) &&
            headers.ValueKind == JsonValueKind.Object &&
            headers.EnumerateObject().Any();

        if (!response.TryGetProperty("content", out var content) ||
            content.ValueKind != JsonValueKind.Object)
        {
            return hasHeaders ? new ResponseInfo { HasHeaders = true } : ResponseInfo.None;
        }

        return SelectMedia(content, root) is { } selected
            ? new ResponseInfo
            {
                HasContent = true,
                Schema = selected.Schema.ValueKind == JsonValueKind.Undefined ? null : selected.Schema,
                ContentType = selected.MediaType,
                HasHeaders = hasHeaders,
            }
            : hasHeaders ? new ResponseInfo { HasHeaders = true } : ResponseInfo.None;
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
                Deprecated = isObject && schema.TryGetProperty("deprecated", out var deprecated) &&
                    deprecated.ValueKind == JsonValueKind.True,
                Nullable = SchemaTypes.Nullable(schema),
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

    /// <summary>
    /// One <c>components.securitySchemes</c> entry. The type keeps the document's spelling and is
    /// compared case-insensitively; the location is lowercased beside it. The name a scheme sends
    /// under keeps its case because a header or a query name is case-sensitive on the wire.
    /// </summary>
    private static SecurityScheme ReadSecurityScheme(string name, JsonElement node) =>
        node.ValueKind == JsonValueKind.Object
            ? new SecurityScheme
            {
                Name = name,
                Type = Text(node, "type") ?? string.Empty,
                HttpScheme = Text(node, "scheme"),
                Location = Text(node, "in")?.ToLowerInvariant(),
                ParameterName = Text(node, "name"),
            }
            : new SecurityScheme { Name = name, Type = string.Empty };

    /// <summary>
    /// The security alternatives an operation accepts: its own <c>security</c> when it declares
    /// one, and the document's root <c>security</c> otherwise. An empty array — the way an
    /// operation opts out of the root requirement — parses as an empty list rather than falling
    /// back, and a value that is not an array is left to the lint and reads as no requirement here.
    /// </summary>
    private static List<SecurityRequirement> ReadSecurity(JsonElement operation, JsonElement root) =>
        ParseSecurity(operation) ?? ParseSecurity(root) ?? [];

    private static List<SecurityRequirement>? ParseSecurity(JsonElement owner)
    {
        if (!owner.TryGetProperty("security", out var security) ||
            security.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var alternatives = new List<SecurityRequirement>();
        foreach (var entry in security.EnumerateArray())
        {
            var requirement = new SecurityRequirement();
            if (entry.ValueKind == JsonValueKind.Object)
            {
                foreach (var scheme in entry.EnumerateObject())
                {
                    requirement.Schemes.Add(scheme.Name);
                }
            }

            alternatives.Add(requirement);
        }

        return alternatives;
    }

    public static string RefName(string reference) => reference[(reference.LastIndexOf('/') + 1)..];
}