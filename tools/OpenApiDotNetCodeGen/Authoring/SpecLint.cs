using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Checks a document before it becomes code and repairs the shapes that can be repaired without
/// guessing: 3.1 documents that still spell nullability as 3.0's <c>nullable</c>. Anything that
/// needs another file — a dangling or external <c>$ref</c>, a Swagger 2.0 document — is reported
/// instead of rewritten.
/// </summary>
internal static class SpecLint
{
    /// <summary>Keys whose values are literal payloads, so a <c>$ref</c> inside them is data.</summary>
    private static readonly HashSet<string> PayloadKeys =
        new(StringComparer.Ordinal) { "example", "examples", "default", "enum", "const" };

    /// <summary>
    /// Keys whose object maps arbitrary names to schemas, so no member name is a keyword.
    /// <c>schemas</c> is one of them: <c>components.schemas</c> accepts any name matching
    /// <c>^[a-zA-Z0-9.\-_]+$</c>, so a schema may be called <c>example</c> or <c>x-internal</c> and
    /// that name is neither a payload key nor an extension.
    /// </summary>
    private static readonly HashSet<string> SchemaMapKeys =
        new(StringComparer.Ordinal)
        {
            "schemas", "properties", "patternProperties", "$defs", "definitions", "dependentSchemas",
        };

    /// <summary>
    /// Whether a key is a specification extension. OpenAPI lets an extension hold any JSON and leaves
    /// its meaning to whoever defined it, so no pass reads one as OpenAPI: a <c>$ref</c>, <c>oneOf</c>
    /// or <c>nullable</c> inside one is the extension's own data, not a reference, a union or a repair
    /// site. Only a name map is exempt from the test, because there the key is a name.
    /// </summary>
    private static bool IsExtension(string key) => key.StartsWith("x-", StringComparison.Ordinal);

    /// <summary>
    /// Keys whose value the generator reads as a schema in its own right. <c>additionalProperties</c>
    /// is absent on purpose: OpenAPI 3.0 accepts a boolean there, and the loader never reads it.
    /// </summary>
    private static readonly HashSet<string> SchemaChildKeys =
        new(StringComparer.Ordinal) { "items", "not", "allOf", "anyOf", "oneOf" };

    public static LintReport Analyze(
        JsonObject document,
        bool fix = false,
        string? fallbackBaseUrl = null)
    {
        var findings = new List<LintFinding>();

        CheckVersion(document, findings);
        CheckInfo(document, findings);
        CheckSchemas(document, findings);
        CheckBooleanSchemas(document, findings);
        CheckSchemaKeywords(document, findings);
        CheckNullableFlags(document, "#", findings);
        CheckPaths(document, findings);
        CheckComponentBodies(document, findings);
        CheckRefs(document, "$", document, findings, new HashSet<string>(StringComparer.Ordinal));
        var unions = new UnionSites();
        CheckUnsupported(document, document, "$", findings, unions, ModelBases(document));
        unions.Flush(findings);
        CheckServers(document, findings, fallbackBaseUrl);
        CheckWebhooks(document, findings);

        if (fix)
        {
            ConvertNullable(document, findings);
        }

        return new LintReport(findings);
    }

    private static void CheckVersion(JsonObject document, List<LintFinding> findings)
    {
        if (SpecDocument.VersionText(document["openapi"]) is not { Length: > 0 } version)
        {
            findings.Error(SpecDocument.VersionText(document["swagger"]) is { Length: > 0 } swagger
                ? $"Swagger {swagger} documents are not supported; expected OpenAPI 3.0.x, 3.1.x or 3.2.x"
                : "missing 'openapi' version; expected OpenAPI 3.0.x, 3.1.x or 3.2.x");
            return;
        }

        if (!SpecDocument.IsSupportedVersion(version))
        {
            findings.Error($"unsupported OpenAPI version '{version}'; expected OpenAPI 3.0.x, 3.1.x or 3.2.x");
        }
    }

    private static void CheckInfo(JsonObject document, List<LintFinding> findings)
    {
        if (document["info"] is not JsonObject info)
        {
            findings.Warning("no info block; refresh cannot name the spec file");
            return;
        }

        if (StringValue(info["title"]) is not { Length: > 0 })
        {
            findings.Warning("info.title is missing");
        }

        if (StringValue(info["version"]) is not { Length: > 0 })
        {
            findings.Warning("info.version is missing");
        }
    }

    private static void CheckSchemas(JsonObject document, List<LintFinding> findings)
    {
        if (!document.ContainsKey("components"))
        {
            findings.Warning("no components.schemas; no component models to generate");
            return;
        }

        // A present null is a shape error rather than an absent block: the loader dereferences
        // this key, so the two readings would differ in outcome.
        if (document["components"] is not JsonObject components)
        {
            findings.Error("components is not an object");
            return;
        }

        if (!components.ContainsKey("schemas"))
        {
            findings.Warning("no components.schemas; no component models to generate");
            return;
        }

        if (components["schemas"] is not JsonObject schemas)
        {
            findings.Error("components.schemas is not an object");
            return;
        }

        var types = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (name, node) in schemas)
        {
            if (node is not JsonObject && !IsBoolean(node))
            {
                findings.Error($"#/components/schemas/{name}: schema is not an object");
                continue;
            }

            // A boolean root is reported by CheckBooleanSchemas when the dialect does not allow it.
            var type = Naming.Pascal(name);
            if (!types.TryGetValue(type, out var owners))
            {
                types[type] = owners = [];
            }

            owners.Add(name);
        }

        foreach (var (type, owners) in types)
        {
            if (owners.Count > 1)
            {
                findings.Error($"schemas {string.Join(", ", owners)} all map to the C# type '{type}'");
            }
        }
    }

    /// <summary>
    /// A boolean schema is legal only from OpenAPI 3.1 on. A 3.0 document that reaches one where the
    /// generator reads a schema is reported, so a root, a <c>properties</c> member, an <c>items</c>
    /// value, an <c>allOf</c> part and a parameter or media-type <c>schema</c> all behave alike.
    /// From 3.1 on, <c>true</c> is read as raw JSON, which admits every value; <c>false</c> admits
    /// none, and that is a constraint no generated C# type can carry, so it is named rather than
    /// dropped.
    /// </summary>
    private static void CheckBooleanSchemas(JsonObject document, List<LintFinding> findings)
    {
        var allowsBoolean = SpecDocument.Dialect(document) != "3.0";
        WalkSchemas(document, "#", findings, allowsBoolean);
    }

    /// <summary>Finds the schema positions outside <c>components.schemas</c> and checks each one.</summary>
    private static void WalkSchemas(
        JsonNode? node,
        string where,
        List<LintFinding> findings,
        bool allowsBoolean,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var (key, child) in item)
                {
                    // Callbacks and webhooks are warned about and not read, so a schema in them is not
                    // a schema this generator loads; an extension is not read at all.
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key) || key is "callbacks" or "webhooks"))
                    {
                        continue;
                    }

                    if (key == "schema")
                    {
                        CheckBooleanSchema(child, $"{where}/schema", findings, allowsBoolean);
                        continue;
                    }

                    if (key == "schemas" && where == "#/components" && child is JsonObject schemas)
                    {
                        foreach (var (name, schema) in schemas)
                        {
                            CheckBooleanSchema(schema, $"{where}/schemas/{name}", findings, allowsBoolean);
                        }

                        continue;
                    }

                    if (!schemaNames && where == "#/components")
                    {
                        // Every component map names its members, so a parameter, response or request
                        // body called "schema" is a name here, not the keyword.
                        WalkSchemas(child, $"{where}/{key}", findings, allowsBoolean, schemaNames: true);
                        continue;
                    }

                    WalkSchemas(
                        child,
                        $"{where}/{key}",
                        findings,
                        allowsBoolean,
                        !schemaNames && SchemaMapKeys.Contains(key));
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    WalkSchemas(array[index], $"{where}[{index}]", findings, allowsBoolean, schemaNames);
                }

                break;
        }
    }

    /// <summary>
    /// Reports a boolean where a schema belongs and descends into the schemas the loader reads
    /// through <c>properties</c>, <c>items</c> and the composition keywords.
    /// </summary>
    private static void CheckBooleanSchema(
        JsonNode? node,
        string where,
        List<LintFinding> findings,
        bool allowsBoolean)
    {
        if (IsBoolean(node))
        {
            if (!allowsBoolean)
            {
                findings.Error($"{where}: boolean schemas are not supported by OpenAPI 3.0");
            }
            else if (node is JsonValue value && value.TryGetValue<bool>(out var accepted) && !accepted)
            {
                findings.Warning($"{where}: a false schema accepts no value, which no generated type can express");
            }

            return;
        }

        switch (node)
        {
            case JsonObject schema:
                foreach (var (key, child) in schema)
                {
                    if (PayloadKeys.Contains(key))
                    {
                        continue;
                    }

                    if (SchemaMapKeys.Contains(key))
                    {
                        if (child is JsonObject members)
                        {
                            foreach (var (name, member) in members)
                            {
                                CheckBooleanSchema(member, $"{where}/{key}/{name}", findings, allowsBoolean);
                            }
                        }

                        continue;
                    }

                    if (SchemaChildKeys.Contains(key))
                    {
                        CheckBooleanSchema(child, $"{where}/{key}", findings, allowsBoolean);
                    }
                }

                break;
            case JsonArray parts:
                for (var index = 0; index < parts.Count; index++)
                {
                    CheckBooleanSchema(parts[index], $"{where}[{index}]", findings, allowsBoolean);
                }

                break;
        }
    }

    /// <summary>
    /// <c>nullable</c> is a boolean flag in a 3.0 document and an unknown annotation from 3.1 on, so a
    /// string, a number or a null where the flag belongs is a shape error rather than a value to read
    /// as absent: the loader would emit a non-nullable member and print nothing. A map of schema names
    /// is exempt, because there <c>nullable</c> is the name of a property or a schema, not a keyword.
    /// </summary>
    private static void CheckNullableFlags(
        JsonNode? node,
        string where,
        List<LintFinding> findings,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                if (!schemaNames &&
                    item.TryGetPropertyValue("nullable", out var flag) &&
                    (flag is null || !IsBoolean(flag)))
                {
                    findings.Error($"{where}/nullable is not a boolean");
                }

                foreach (var (key, value) in item)
                {
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key) || key is "callbacks" or "webhooks"))
                    {
                        continue;
                    }

                    CheckNullableFlags(
                        value,
                        $"{where}/{key}",
                        findings,
                        !schemaNames && SchemaMapKeys.Contains(key));
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    CheckNullableFlags(array[index], $"{where}[{index}]", findings, schemaNames);
                }

                break;
        }
    }

    private static bool IsBoolean(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<bool>(out _);

    /// <summary>
    /// A schema keyword whose value the loader cannot read is reported rather than read as absent:
    /// a <c>type</c> that is not a string or an array of strings becomes <c>JsonElement</c>, an
    /// <c>items</c> that is not a schema becomes <c>List&lt;JsonElement&gt;</c>, and a
    /// <c>schema</c> at a parameter, body or response that is not an object leaves nothing to type.
    /// The walk reaches the positions <see cref="WalkSchemas"/> does, in every dialect; a boolean
    /// stays a legal 3.1 schema and a 3.0 error of its own.
    /// </summary>
    private static void CheckSchemaKeywords(JsonObject document, List<LintFinding> findings) =>
        WalkSchemaKeywords(document, "#", findings);

    /// <summary>Finds the schema positions outside <c>components.schemas</c> and checks each one.</summary>
    private static void WalkSchemaKeywords(
        JsonNode? node,
        string where,
        List<LintFinding> findings,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var (key, child) in item)
                {
                    // Callbacks and webhooks are warned about and not read, so a schema in them is not
                    // one this generator loads; an extension and a payload are data.
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key) || key is "callbacks" or "webhooks"))
                    {
                        continue;
                    }

                    if (!schemaNames && key == "schema")
                    {
                        if (child is JsonObject || IsBoolean(child))
                        {
                            CheckSchemaKeyword(child, $"{where}/schema", findings);
                        }
                        else
                        {
                            findings.Error($"{where}/schema is not a schema object");
                        }

                        continue;
                    }

                    if (!schemaNames &&
                        key == "schemas" &&
                        where == "#/components" &&
                        child is JsonObject schemas)
                    {
                        // A member that is not a schema at all is reported by CheckSchemas.
                        foreach (var (name, schema) in schemas)
                        {
                            if (schema is JsonObject || IsBoolean(schema))
                            {
                                CheckSchemaKeyword(schema, $"{where}/schemas/{name}", findings);
                            }
                        }

                        continue;
                    }

                    if (!schemaNames && where == "#/components")
                    {
                        // Every other component map names its members too: components.parameters may
                        // hold a parameter called "schema", and its own schema keyword is one level
                        // down where the member is walked as a parameter.
                        WalkSchemaKeywords(child, $"{where}/{key}", findings, schemaNames: true);
                        continue;
                    }

                    WalkSchemaKeywords(
                        child,
                        $"{where}/{key}",
                        findings,
                        !schemaNames && SchemaMapKeys.Contains(key));
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    WalkSchemaKeywords(array[index], $"{where}[{index}]", findings, schemaNames);
                }

                break;
        }
    }

    /// <summary>
    /// Checks one schema's own keywords and descends through the name maps and composition keywords
    /// the loader reads. A payload is data and a member of a name map is a name, as everywhere else.
    /// </summary>
    private static void CheckSchemaKeyword(JsonNode? node, string where, List<LintFinding> findings)
    {
        if (node is not JsonObject schema)
        {
            return;
        }

        if (schema.TryGetPropertyValue("type", out var type) && !IsTypeName(type))
        {
            findings.Error($"{where}/type is not a string or an array of strings");
        }

        if (schema.TryGetPropertyValue("items", out var items) &&
            items is not JsonObject &&
            !IsBoolean(items))
        {
            findings.Error($"{where}/items is not a schema object");
        }

        // The loader reads a discriminator only as an object, a properties only as a map, a required
        // only as an array of strings, a readOnly or writeOnly only as a boolean and an enum only as
        // an array, so any other shape would drop the polymorphism, the member, the remark or the
        // allowed values with nothing printed.
        if (schema.TryGetPropertyValue("discriminator", out var discriminator) &&
            discriminator is not JsonObject)
        {
            findings.Error($"{where}/discriminator is not an object");
        }

        if (schema.TryGetPropertyValue("properties", out var properties) && properties is not JsonObject)
        {
            findings.Error($"{where}/properties is not an object");
        }

        if (schema.TryGetPropertyValue("required", out var required) && !IsNameList(required))
        {
            findings.Error($"{where}/required is not an array of strings");
        }

        if (schema.TryGetPropertyValue("readOnly", out var readOnly) && !IsBoolean(readOnly))
        {
            findings.Error($"{where}/readOnly is not a boolean");
        }

        if (schema.TryGetPropertyValue("writeOnly", out var writeOnly) && !IsBoolean(writeOnly))
        {
            findings.Error($"{where}/writeOnly is not a boolean");
        }

        if (schema.TryGetPropertyValue("enum", out var allowed) && allowed is not JsonArray)
        {
            findings.Error($"{where}/enum is not an array");
        }

        foreach (var (key, child) in schema)
        {
            if (PayloadKeys.Contains(key))
            {
                continue;
            }

            if (SchemaMapKeys.Contains(key))
            {
                if (child is JsonObject members)
                {
                    foreach (var (name, member) in members)
                    {
                        if (member is JsonObject || IsBoolean(member))
                        {
                            CheckSchemaKeyword(member, $"{where}/{key}/{name}", findings);
                        }
                        else
                        {
                            findings.Error($"{where}/{key}/{name} is not a schema object");
                        }
                    }
                }

                continue;
            }

            if (SchemaChildKeys.Contains(key))
            {
                // `items` is reported above when it is neither a schema nor a boolean.
                if (key == "items" && child is not JsonObject && !IsBoolean(child))
                {
                    continue;
                }

                CheckSchemaPart(child, $"{where}/{key}", findings);
            }
        }
    }

    /// <summary>Descends into one composition keyword's value: a schema or an array of them.</summary>
    private static void CheckSchemaPart(JsonNode? part, string where, List<LintFinding> findings)
    {
        if (part is JsonObject || IsBoolean(part))
        {
            CheckSchemaKeyword(part, where, findings);
            return;
        }

        if (part is JsonArray parts)
        {
            for (var index = 0; index < parts.Count; index++)
            {
                if (parts[index] is JsonObject || IsBoolean(parts[index]))
                {
                    CheckSchemaKeyword(parts[index], $"{where}[{index}]", findings);
                }
                else
                {
                    findings.Error($"{where}[{index}] is not a schema object");
                }
            }

            return;
        }

        findings.Error($"{where} is not a schema object");
    }

    /// <summary>
    /// A <c>type</c> is one type name or, from 3.1 on, an array of them. A number, a boolean, a null
    /// or an array holding anything but strings is a value the loader cannot read.
    /// </summary>
    private static bool IsTypeName(JsonNode? type) =>
        type is JsonValue scalar
            ? scalar.GetValueKind() == JsonValueKind.String
            : type is JsonArray names &&
                names.All(name => name is JsonValue entry && entry.GetValueKind() == JsonValueKind.String);

    /// <summary>
    /// A <c>required</c> value is a list of property names, so every entry must be a string: the loader
    /// skips anything else, which would silently emit the property as optional.
    /// </summary>
    private static bool IsNameList(JsonNode? value) =>
        value is JsonArray names &&
        names.All(name => name is JsonValue entry && entry.GetValueKind() == JsonValueKind.String);

    /// <summary>
    /// The fields a Path Item Object has besides the methods, which are checked as their own set.
    /// OpenAPI 3.2 gives a method with no fixed field a place in <c>additionalOperations</c>, so a
    /// key outside both sets is a field the loader does not read.
    /// </summary>
    private static readonly HashSet<string> PathItemFields =
        new(StringComparer.Ordinal)
        {
            "$ref", "summary", "description", "servers", "parameters", "additionalOperations",
        };

    private static void CheckPaths(JsonObject document, List<LintFinding> findings)
    {
        if (!document.ContainsKey("paths"))
        {
            findings.Warning("no paths block; no operations to generate");
            return;
        }

        // As with components, a present null is a shape error, not an absent block.
        if (document["paths"] is not JsonObject paths)
        {
            findings.Error("paths is not an object");
            return;
        }

        // Members of one cycle reach it through different paths, so the set of pointers a walk
        // followed names the cycle itself; the first walk reports it and the rest stay quiet.
        var reportedLoops = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, node) in paths)
        {
            // The Paths Object accepts extensions beside its paths.
            if (IsExtension(path))
            {
                continue;
            }

            // Every other member is a path template, and a template begins with '/'. A key that
            // does not would become a folder, a route constant and a request URL the document never
            // described, so it is refused instead.
            if (!path.StartsWith('/'))
            {
                findings.Error($"{path}: a path template must begin with '/'");
                continue;
            }

            if (node is not JsonObject item)
            {
                findings.Error($"{path}: path item is not an object");
                continue;
            }

            CheckPathItemRef(path, item, document, findings, reportedLoops);

            // A path item reached through $ref is checked as the loader reads it: the target's
            // members with the referring object's own members winning.
            var resolved = ResolvePathItem(item, document);
            var effectivePathParameters = CheckParameters(path, Parameters(resolved, path, findings), document, findings);
            CheckPathParameterNames(path, path, effectivePathParameters, findings);
            CheckDuplicates(path, effectivePathParameters, findings);
            if (resolved["servers"] is { } pathServers)
            {
                if (pathServers is JsonArray { Count: > 0 })
                {
                    findings.Warning(
                        $"{path}: path-level servers are ignored; only the document's servers[0].url is read");
                }
                else if (pathServers is not JsonArray)
                {
                    findings.Error($"{path}: servers is not an array");
                }
            }

            foreach (var (verb, operationNode) in resolved)
            {
                if (!SpecLoader.Verbs.Contains(verb))
                {
                    // A path item holds only its fixed fields, the methods among them, and
                    // additionalOperations for a method that has no fixed field. Anything else is
                    // not read, so a key carrying an operation is named rather than dropped.
                    if (!PathItemFields.Contains(verb) && !IsExtension(verb))
                    {
                        findings.Warning(
                            $"{path}: '{verb}' is not a path item field; a method without a fixed field belongs inside additionalOperations");
                    }

                    continue;
                }

                CheckOperation(path, verb.ToLowerInvariant(), operationNode, effectivePathParameters, document, findings);
            }

            if (!resolved.TryGetPropertyValue("additionalOperations", out var additionalNode) ||
                additionalNode is null)
            {
                continue;
            }

            if (additionalNode is not JsonObject additional)
            {
                findings.Error($"{path}: additionalOperations is not an object");
                continue;
            }

            foreach (var (method, operationNode) in additional)
            {
                if (SpecLoader.Verbs.Contains(method))
                {
                    findings.Error(
                        $"{path}: additionalOperations must not also define '{method}' through a fixed field");
                    continue;
                }

                // The key is sent as the method, and HttpMethod refuses a token it cannot carry,
                // so an operation generated from one would throw on its first call.
                if (!SpecLoader.IsMethodToken(method))
                {
                    findings.Error(
                        $"{path}: additionalOperations key '{method}' is not an HTTP method token");
                    continue;
                }

                CheckOperation(path, method, operationNode, effectivePathParameters, document, findings);
            }
        }
    }

    /// <summary>
    /// Follows a path item's <c>$ref</c> chain the way the loader does. A chain that returns to a
    /// pointer it already followed, or that ends at something other than a Path Item Object, leaves
    /// the path with no operation at all, so both are named instead of quietly dropping the path.
    /// <paramref name="reportedLoops"/> holds the cycles already reported by another path.
    /// </summary>
    private static void CheckPathItemRef(
        string path,
        JsonObject item,
        JsonObject document,
        List<LintFinding> findings,
        HashSet<string> reportedLoops)
    {
        var followed = new HashSet<string>(StringComparer.Ordinal);
        var current = item;
        while (current["$ref"] is { } node)
        {
            // A $ref CheckRefs cannot read or resolve is already reported there.
            if (StringValue(node) is not { } reference || !JsonPointers.IsLocal(reference))
            {
                return;
            }

            if (!followed.Add(reference))
            {
                var cycle = string.Join(",", followed.Order(StringComparer.Ordinal));
                if (reportedLoops.Add(cycle))
                {
                    findings.Error($"{path}: path item $ref chain loops at '{reference}'");
                }

                return;
            }

            if (JsonPointers.Resolve(document, reference) is not { } target)
            {
                return;
            }

            if (target is not JsonObject targetItem)
            {
                findings.Error($"{path}: path item $ref '{reference}' does not name an object");
                return;
            }

            current = targetItem;
        }
    }

    /// <summary>
    /// Reads a path item the way the loader does: a <c>$ref</c> target's members are merged under
    /// the referring object's own members, which win, and the walk stops at a pointer it has
    /// already followed or cannot resolve, keeping what it has. The loader generates from that
    /// same object, so the checks run on the item the client is built from rather than on the
    /// reference alone; the unusable chain itself is reported by <see cref="CheckPathItemRef"/>.
    /// </summary>
    private static JsonObject ResolvePathItem(JsonObject item, JsonObject document)
    {
        var current = item;
        var followed = new HashSet<string>(StringComparer.Ordinal);
        while (
            current["$ref"] is { } node &&
            StringValue(node) is { } reference &&
            JsonPointers.IsLocal(reference) &&
            followed.Add(reference) &&
            JsonPointers.Resolve(document, reference) is JsonObject target)
        {
            var merged = new JsonObject();
            foreach (var (key, value) in target)
            {
                merged[key] = value?.DeepClone();
            }

            foreach (var (key, value) in current)
            {
                if (key != "$ref")
                {
                    merged[key] = value?.DeepClone();
                }
            }

            current = merged;
        }

        return current;
    }

    private static void CheckOperation(
        string path,
        string verb,
        JsonNode? operationNode,
        List<JsonObject> pathParameters,
        JsonObject document,
        List<LintFinding> findings)
    {
        var where = $"{verb.ToUpperInvariant()} {path}";
        if (operationNode is not JsonObject operation)
        {
            findings.Error($"{where}: operation is not an object");
            return;
        }

        var effectiveParameters = CheckParameters(where, Parameters(operation, where, findings), document, findings);
        CheckPathParameterNames(where, path, effectiveParameters, findings);
        CheckResponses(where, operation, document, findings);
        CheckRequestBody(where, operation, document, findings);
        CheckQueryStringConflict(where, pathParameters, effectiveParameters, findings);

        if (operation["callbacks"] is { } callbacks)
        {
            if (callbacks is JsonObject { Count: > 0 })
            {
                findings.Warning($"{where}: callbacks are not generated");
            }
            else if (callbacks is not JsonObject)
            {
                findings.Error($"{where}: callbacks is not an object");
            }
        }

        if (operation["servers"] is { } operationServers)
        {
            if (operationServers is JsonArray { Count: > 0 })
            {
                findings.Warning(
                    $"{where}: operation servers are ignored; only the document's servers[0].url is read");
            }
            else if (operationServers is not JsonArray)
            {
                findings.Error($"{where}: servers is not an array");
            }
        }
    }

    private static JsonArray? Parameters(JsonObject owner, string where, List<LintFinding> findings)
    {
        if (!owner.TryGetPropertyValue("parameters", out var node) || node is null)
        {
            return null;
        }

        if (node is JsonArray array)
        {
            return array;
        }

        findings.Error($"{where}: parameters is not an array");
        return null;
    }

    /// <summary>
    /// Checks the reusable responses and request bodies a local <c>$ref</c> can inline. The loader
    /// resolves them at the use site, so a malformed media map here would drop the declared body
    /// with nothing left for the operation's own check to see.
    /// </summary>
    private static void CheckComponentBodies(JsonObject document, List<LintFinding> findings)
    {
        if (document["components"] is not JsonObject components)
        {
            return;
        }

        if (components.TryGetPropertyValue("responses", out var responsesNode) && responsesNode is not null)
        {
            if (responsesNode is not JsonObject responses)
            {
                findings.Error("components.responses is not an object");
            }
            else
            {
                foreach (var (name, node) in responses)
                {
                    var where = $"#/components/responses/{name}";
                    if (node is not JsonObject response)
                    {
                        findings.Error($"{where}: response is not an object");
                        continue;
                    }

                    var (target, nested) = RefTarget(document, response, where, "responses", findings);
                    if (target is not null && !nested)
                    {
                        CheckResponseObject(where, target, findings, status: null);
                    }
                }
            }
        }

        if (components.TryGetPropertyValue("requestBodies", out var bodiesNode) && bodiesNode is not null)
        {
            if (bodiesNode is not JsonObject bodies)
            {
                findings.Error("components.requestBodies is not an object");
            }
            else
            {
                foreach (var (name, node) in bodies)
                {
                    var where = $"#/components/requestBodies/{name}";
                    if (node is not JsonObject body)
                    {
                        findings.Error($"{where}: requestBody is not an object");
                        continue;
                    }

                    CheckRequestBodyObject(where, body, findings);
                }
            }
        }
    }

    private static void CheckResponses(
        string where,
        JsonObject operation,
        JsonObject document,
        List<LintFinding> findings)
    {
        if (!operation.TryGetPropertyValue("responses", out var node) || node is null)
        {
            return;
        }

        if (node is not JsonObject responses)
        {
            findings.Error($"{where}: responses is not an object");
            return;
        }

        foreach (var (status, response) in responses)
        {
            // A Responses Object accepts extensions beside its status codes.
            if (IsExtension(status))
            {
                continue;
            }

            if (response is not JsonObject item)
            {
                findings.Error($"{where}: response '{status}' is not an object");
                continue;
            }

            // A reference to a component response is checked at the component, so following it here
            // would report the same malformed media map twice.
            if (NamesComponentEntry(item, "responses"))
            {
                continue;
            }

            var site = $"{where} response {status}";
            var (target, _) = RefTarget(document, item, site, "responses", findings);
            if (target is not null)
            {
                CheckResponseObject(site, target, findings, status);
            }
        }
    }

    private static void CheckRequestBody(
        string where,
        JsonObject operation,
        JsonObject document,
        List<LintFinding> findings)
    {
        if (!operation.TryGetPropertyValue("requestBody", out var node))
        {
            return;
        }

        if (node is not JsonObject body)
        {
            findings.Error($"{where}: requestBody is not an object");
            return;
        }

        if (NamesComponentEntry(body, "requestBodies"))
        {
            // The component pass shape-checks this entry; only a per-operation pass can say what
            // the method will send for it.
            if (StringValue(body["$ref"]) is { } reference &&
                JsonPointers.Resolve(document, reference) is JsonObject component)
            {
                CheckMultipartBody(where, component, document, findings);
            }

            return;
        }

        var site = $"{where} requestBody";
        var (target, _) = RefTarget(document, body, site, "requestBodies", findings);
        if (target is not null)
        {
            CheckRequestBodyObject(site, target, findings);
            CheckMultipartBody(where, target, document, findings);
        }
    }

    /// <summary>
    /// A Request Body Object carries a <c>content</c> map, so a body written without one — and a
    /// <c>$ref</c> naming a schema, which has none — is an error rather than a client method that
    /// silently takes no body at all.
    /// </summary>
    private static void CheckRequestBodyObject(string where, JsonObject body, List<LintFinding> findings)
    {
        if (body["content"] is null)
        {
            findings.Error($"{where}: content is missing");
            return;
        }

        CheckMediaMap(where, body, findings);
    }

    /// <summary>
    /// A multipart body is sent as one part per schema property — a <c>format: binary</c> property
    /// as a file part, a scalar as a text field and anything else as a JSON part — so a schema that
    /// names its parts passes without a finding. An array is one part per entry, its entries as
    /// text or JSON, or one part holding the entries comma-joined when its encoding turns
    /// <c>explode</c> off, and the encoding's <c>contentType</c> is the media type the part carries.
    /// A schema that names no property keeps the single <c>files[0]</c> file part, because the
    /// document leaves the part names unsaid; one that declares an empty map is called out, since
    /// the form is then sent with no part at all. What is left of an array or an encoding is a
    /// boundary: an array of files, or of entries typed as raw JSON, travels as one JSON part, and
    /// an encoding's style, headers and <c>allowReserved</c> are not read.
    /// </summary>
    private static void CheckMultipartBody(
        string where,
        JsonObject body,
        JsonObject document,
        List<LintFinding> findings)
    {
        if (body["content"] is not JsonObject content || SelectedMedia(content) is not { } selected)
        {
            return;
        }

        var bare = MediaTypes.Bare(selected.MediaType);
        if (!bare.StartsWith("multipart/", StringComparison.Ordinal))
        {
            return;
        }

        if (bare is not ("multipart/form-data" or "multipart/*"))
        {
            findings.Warning($"{where}: '{selected.MediaType}' is sent as multipart/form-data");
        }

        if (selected.Media["schema"] is not JsonObject schema)
        {
            findings.Warning(
                $"{where}: multipart body has no schema; one file part named 'files[0]' is sent");
            return;
        }

        // A reference is followed the way the loader follows it — only into a component schema, and
        // along a chain — because the part names live in the schema it points at. A pointer that
        // names nothing is reported by the run's own reference check.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var depth = 0; depth < 8; depth++)
        {
            if (StringValue(schema["$ref"]) is not { } pointer ||
                !pointer.StartsWith("#/components/schemas/", StringComparison.Ordinal) ||
                !seen.Add(pointer) ||
                JsonPointers.Resolve(document, pointer) is not JsonObject next)
            {
                break;
            }

            schema = next;
        }

        if (schema["properties"] is not JsonObject properties)
        {
            findings.Warning(
                $"{where}: multipart body schema names no parts; one file part named 'files[0]' is sent");
            return;
        }

        if (properties.Count == 0)
        {
            findings.Warning($"{where}: multipart body declares no parts; the form is sent empty");
            return;
        }

        // An array part is one part per entry — a scalar as text, a model or another named type as
        // JSON — unless its encoding turns `explode` off, which asks for the one part. What cannot
        // be split is a file entry, which needs a name of its own per part, and an entry the run
        // can only type as raw JSON; both keep the one JSON part the array is written as.
        var encodingMap = selected.Media["encoding"] as JsonObject;
        foreach (var (name, node) in properties)
        {
            var part = ResolvedSchema(node, document);
            if (part is null || DeclaredType(part) != "array")
            {
                continue;
            }

            if (encodingMap?[name] is JsonObject entry &&
                entry["explode"] is JsonValue explode &&
                explode.GetValueKind() == JsonValueKind.False)
            {
                continue;
            }

            if (!NamesPartPerEntry(part, document))
            {
                findings.Warning(
                    $"{where}: multipart part '{name}' is an array of items that cannot be sent one part per entry - a file or an entry typed as raw JSON; one JSON part is sent instead");
            }
        }

        if (selected.Media["encoding"] is JsonObject encoding)
        {
            foreach (var (name, node) in encoding)
            {
                if (node is not JsonObject entry)
                {
                    continue;
                }

                if (StringValue(entry["style"]) is { } style && style != "form")
                {
                    findings.Warning(
                        $"{where}: multipart part '{name}' encoding style '{style}' is not read");
                }

                if (entry["headers"] is JsonObject headers && headers.Count > 0)
                {
                    findings.Warning(
                        $"{where}: multipart part '{name}' encoding headers are not read");
                }

                if (entry["allowReserved"] is JsonValue reserved &&
                    reserved.GetValueKind() == JsonValueKind.True)
                {
                    findings.Warning(
                        $"{where}: multipart part '{name}' encoding allowReserved is not read");
                }

                if (StringValue(entry["contentType"]) is { } contentType &&
                    contentType.Contains('*', StringComparison.Ordinal))
                {
                    findings.Warning(
                        $"{where}: multipart part '{name}' encoding contentType '{contentType}' is not a media type and is not applied");
                }
            }
        }
    }

    /// <summary>
    /// The schema a part names, with a chain of <c>$ref</c>s into component schemas followed the way
    /// the loader follows one. A pointer that names nothing is reported by the run's own reference
    /// check, so it leaves the node as written.
    /// </summary>
    private static JsonObject? ResolvedSchema(JsonNode? node, JsonObject document)
    {
        var schema = node as JsonObject;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (schema is not null)
        {
            if (StringValue(schema["$ref"]) is not { } pointer ||
                !pointer.StartsWith("#/components/schemas/", StringComparison.Ordinal) ||
                !seen.Add(pointer) ||
                JsonPointers.Resolve(document, pointer) is not JsonObject next)
            {
                break;
            }

            schema = next;
        }

        return schema;
    }

    /// <summary>
    /// True when an array part's entries are sent as parts of their own: a scalar, a model named
    /// by a reference, an object written in place without a <c>properties</c> map (a map of raw
    /// values), an array written in place, or any of those a reference names. A file entry needs a
    /// name of its own per part, and an entry the run can only type as raw JSON keeps the one part
    /// the array is written as.
    /// </summary>
    private static bool NamesPartPerEntry(JsonObject part, JsonObject document)
    {
        if (part["items"] is not JsonObject items)
        {
            return false;
        }

        // A reference names a model, or — for a scalar root — the shape it holds; one that
        // resolves nowhere is reported by the run's own reference check and types as raw JSON.
        var referenced = items["$ref"] is not null;
        var resolved = ResolvedSchema(items, document) ?? items;
        if (referenced && ReferenceEquals(resolved, items))
        {
            return false;
        }

        if (StringValue(resolved["format"]) == "binary")
        {
            return false;
        }

        return DeclaredType(resolved) switch
        {
            "string" or "integer" or "number" or "boolean" or "array" => true,
            // An object the document writes in place under a part is typed as raw JSON, because a
            // form body is read as fields rather than as models.
            "object" => referenced || resolved["properties"] is not JsonObject,
            _ => false,
        };
    }

    /// <summary>
    /// The single type name a schema declares, read the way <c>SchemaTypes.Name</c> reads it: a 3.1
    /// <c>type</c> array names its one non-null entry, and a schema that names none or unions more
    /// than one types as raw JSON.
    /// </summary>
    private static string? DeclaredType(JsonObject schema)
    {
        if (schema["type"] is not { } type)
        {
            return null;
        }

        if (StringValue(type) is { } one)
        {
            return one;
        }

        if (type is not JsonArray names)
        {
            return null;
        }

        string? only = null;
        foreach (var entry in names)
        {
            if (StringValue(entry) is not { } name || name == "null")
            {
                continue;
            }

            if (only is not null && only != name)
            {
                return null;
            }

            only = name;
        }

        return only;
    }

    /// <summary>
    /// The representation the loader reads when a content map offers several: one that carries a
    /// schema first, then the highest-ranked media type — the order <c>SpecLoader.SelectMedia</c>
    /// applies.
    /// </summary>
    private static (string MediaType, JsonObject Media)? SelectedMedia(JsonObject content)
    {
        (string MediaType, JsonObject Media)? chosen = null;
        var chosenRank = 0;
        var chosenSchema = false;
        foreach (var (mediaType, node) in content)
        {
            if (node is not JsonObject media)
            {
                continue;
            }

            var rank = MediaTypes.Rank(mediaType);
            var hasSchema = media["schema"] is not null;
            var better = chosen is null ||
                (hasSchema && !chosenSchema) ||
                (hasSchema == chosenSchema &&
                    (rank < chosenRank ||
                        (rank == chosenRank &&
                            string.CompareOrdinal(mediaType, chosen.Value.MediaType) < 0)));
            if (better)
            {
                chosen = (mediaType, media);
                chosenRank = rank;
                chosenSchema = hasSchema;
            }
        }

        return chosen;
    }

    /// <summary>
    /// A Response Object is recognised by its required <c>description</c>, a field the loader never
    /// reads: an object without one is not a response, and the operation would come out as
    /// <c>Task</c> with nothing said about it. The specification requires the field, so the check
    /// applies to a response written inline as well as to one reached through a <c>$ref</c>.
    /// </summary>
    /// <param name="status">
    /// The key the response is written under, or <see langword="null"/> at
    /// <c>#/components/responses</c>, where a shared response has no status of its own.
    /// </param>
    private static void CheckResponseObject(
        string where,
        JsonObject response,
        List<LintFinding> findings,
        string? status)
    {
        if (response["description"] is null)
        {
            findings.Error($"{where}: description is missing");
        }

        CheckMediaMap(where, response, findings);

        // A header the selected response declares reaches its caller on the ApiResponse envelope,
        // so only a status the loader never selects - an error response, say - still loses its
        // headers. A component response has no status, so it says nothing either way.
        if (response.TryGetPropertyValue("headers", out var headers))
        {
            if (headers is not JsonObject headerMap)
            {
                findings.Error($"{where}: headers is not an object");
            }
            else if (headerMap.Count > 0 && status is not null && !IsSelectableStatus(status))
            {
                findings.Warning($"{where}: response headers are not generated");
            }
        }

        if (response.TryGetPropertyValue("links", out var links))
        {
            if (links is JsonObject { Count: > 0 })
            {
                findings.Warning($"{where}: response links are not generated");
            }
            else if (links is not JsonObject)
            {
                findings.Error($"{where}: links is not an object");
            }
        }
    }

    /// <summary>
    /// Mirrors the keys <c>SpecLoader.ReadResponse</c> selects from — an exact 2xx code, the
    /// <c>2XX</c> range or <c>default</c> — so the header rule follows what the loader will carry.
    /// </summary>
    private static bool IsSelectableStatus(string status) =>
        status == "default" ||
        status.Equals("2XX", StringComparison.OrdinalIgnoreCase) ||
        (int.TryParse(status, NumberStyles.None, CultureInfo.InvariantCulture, out var code) &&
            code is >= 200 and <= 299);

    /// <summary>
    /// Follows the <c>$ref</c> a request body or a response is written as, the way the loader's
    /// <c>Resolve</c> does, and answers the object at the end of the chain. The second member says
    /// whether the chain ended at a <c>components.&lt;kind&gt;</c> entry, which
    /// <see cref="CheckComponentBodies"/> has already shape-checked. A pointer into another
    /// <c>components</c> folder is reported here, because a schema, a parameter or a path item is not
    /// the object the position requires; a chain that loops, that does not close within the loader's
    /// eight hops, or that ends at something other than an object is reported too, since the loader
    /// would drop the body or the response body without a word. A dangling or external pointer is
    /// left to <see cref="CheckRefs"/>.
    /// </summary>
    private static (JsonObject? Target, bool ComponentEntry) RefTarget(
        JsonObject document,
        JsonObject entry,
        string where,
        string kind,
        List<LintFinding> findings)
    {
        var current = entry;
        var componentEntry = false;
        var followed = new HashSet<string>(StringComparer.Ordinal);
        while (current.ContainsKey("$ref"))
        {
            if (StringValue(current["$ref"]) is not { } reference || !JsonPointers.IsLocal(reference))
            {
                return (null, false);
            }

            if (ComponentFolder(reference) is { } folder && folder != kind)
            {
                findings.Error(
                    $"{where}: $ref '{reference}' names {ComponentNoun(folder)}, not {ComponentNoun(kind)}");
                return (null, false);
            }

            if (!followed.Add(reference))
            {
                findings.Error($"{where}: $ref chain loops at '{reference}'");
                return (null, false);
            }

            if (followed.Count > 8)
            {
                findings.Error($"{where}: $ref chain does not close within eight hops");
                return (null, false);
            }

            if (JsonPointers.Resolve(document, reference) is not { } resolved)
            {
                return (null, false);
            }

            if (resolved is not JsonObject target)
            {
                findings.Error($"{where}: $ref '{reference}' does not name an object");
                return (null, false);
            }

            current = target;
            componentEntry = ComponentFolder(reference) == kind;
        }

        return (current, componentEntry);
    }

    /// <summary>
    /// The <c>components</c> folder a local pointer names, such as <c>schemas</c>, or
    /// <see langword="null"/> when it names no entry inside <c>components</c>.
    /// </summary>
    private static string? ComponentFolder(string reference)
    {
        const string prefix = "#/components/";
        if (!reference.StartsWith(prefix, StringComparison.Ordinal) || reference.Length == prefix.Length)
        {
            return null;
        }

        var rest = reference[prefix.Length..];
        var slash = rest.IndexOf('/');
        return slash < 0 ? null : rest[..slash];
    }

    /// <summary>Names a <c>components</c> folder the way a message reads it: <c>a schema</c>.</summary>
    private static string ComponentNoun(string folder) => folder switch
    {
        "schemas" => "a schema",
        "responses" => "a response",
        "requestBodies" => "a request body",
        "parameters" => "a parameter",
        "examples" => "an example",
        "headers" => "a header",
        "securitySchemes" => "a security scheme",
        "links" => "a link",
        "callbacks" => "a callback",
        "pathItems" => "a path item",
        _ => "a component of another kind",
    };

    /// <summary>Whether a body or a response is written as a reference to its own component map.</summary>
    private static bool NamesComponentEntry(JsonObject entry, string kind) =>
        StringValue(entry["$ref"]) is { } reference && ComponentFolder(reference) == kind;

    private static void CheckMediaMap(string where, JsonObject owner, List<LintFinding> findings)
    {
        if (owner.TryGetPropertyValue("content", out var content) && content is not null)
        {
            CheckContent(where, content, findings);
        }
    }

    private static void CheckContent(string where, JsonNode contentNode, List<LintFinding> findings)
    {
        if (contentNode is not JsonObject content)
        {
            findings.Error($"{where}: content is not an object");
            return;
        }

        foreach (var (mediaType, media) in content)
        {
            if (media is not JsonObject)
            {
                findings.Error($"{where}: media type '{mediaType}' is not an object");
            }
        }
    }

    /// <summary>
    /// Checks each parameter and returns the ones it could read, with a local <c>$ref</c> replaced by
    /// the parameter it names, so the conflict and duplicate checks see what the loader will emit.
    /// </summary>
    private static List<JsonObject> CheckParameters(
        string where,
        JsonArray? parameters,
        JsonObject document,
        List<LintFinding> findings)
    {
        var effective = new List<JsonObject>();
        if (parameters is null)
        {
            return effective;
        }

        foreach (var node in parameters)
        {
            if (node is not JsonObject entry)
            {
                findings.Error($"{where}: parameter is not an object");
                continue;
            }

            // The chain checks report a loop, a chain longer than eight hops, a ref to another component
            // kind and a ref that names no object; a ref that does not resolve at all is CheckRefs'.
            var (parameter, _) = RefTarget(document, entry, where, "parameters", findings);
            if (parameter is null)
            {
                continue;
            }

            effective.Add(parameter);
            var name = StringValue(parameter["name"]) ?? "<unnamed>";
            var location = StringValue(parameter["in"]);
            switch (location)
            {
                case "query" or "querystring" or "header" or "cookie" or "path":
                    break;
                case "body" or "formData":
                    findings.Warning($"{where}: Swagger 2.0 '{location}' parameter '{name}' is ignored");
                    break;
                case null:
                    findings.Error($"{where}: parameter '{name}' has no 'in'");
                    break;
                default:
                    findings.Error($"{where}: parameter '{name}' has unsupported location '{location}'");
                    break;
            }

            if (location == "header" &&
                (name.Equals("Accept", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)))
            {
                findings.Warning($"{where}: header parameter '{name}' is ignored; the transport sets it");
            }

            if (parameter.ContainsKey("content") && parameter.ContainsKey("schema"))
            {
                findings.Error($"{where}: parameter '{name}' has both 'content' and 'schema'");
            }

            // A wrong-typed flag is a shape error at its site, as nullable, readOnly and writeOnly
            // are; reading it as absent would send the value percent-encoded with nothing printed.
            if (parameter.TryGetPropertyValue("allowReserved", out var reserved) && !IsBoolean(reserved))
            {
                findings.Error($"{where}: parameter '{name}' allowReserved is not a boolean");
            }

            if (location == "querystring" && !parameter.ContainsKey("content"))
            {
                findings.Error($"{where}: querystring parameter '{name}' requires 'content'");
            }

            if (!parameter.ContainsKey("schema"))
            {
                CheckParameterContent(where, name, parameter, document, findings);
            }

            if (location == "path" &&
                (!parameter.TryGetPropertyValue("required", out var requiredNode) ||
                    requiredNode is not JsonValue requiredValue ||
                    !requiredValue.TryGetValue<bool>(out var required) ||
                    !required))
            {
                findings.Error($"{where}: path parameter '{name}' must be required");
            }

            if (location == "path" && AllowsNull(parameter["schema"], document))
            {
                findings.Warning($"{where}: path parameter '{name}' allows null; a route segment must carry a value");
            }

            // A query parameter is the only place the name[key] form is sent, so a query
            // deepObject is serialized rather than dropped; elsewhere the style cannot apply.
            if (StringValue(parameter["style"]) == "deepObject" &&
                location is not null and not "query")
            {
                findings.Warning(
                    $"{where}: deepObject parameter '{name}' is not serialized on a {location} parameter");
            }

            if (location is "header" or "cookie" or "path" or "querystring" &&
                parameter["allowReserved"] is JsonValue allowsReserved &&
                allowsReserved.TryGetValue<bool>(out var keepReserved) &&
                keepReserved)
            {
                findings.Warning(
                    $"{where}: allowReserved on {location} parameter '{name}' is ignored; only a query parameter keeps reserved characters");
            }
        }

        return effective;
    }

    /// <summary>
    /// A schema may allow null as a 3.1 <c>type</c> array naming <c>null</c> or as 3.0's
    /// <c>nullable</c> flag, and the checks run before <c>ConvertNullable</c>, so both are read.
    /// A <c>$ref</c> is followed first: the flag lives on the schema it names, not on the reference.
    /// </summary>
    private static bool AllowsNull(JsonNode? schema, JsonObject document)
    {
        var item = schema as JsonObject;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (item is not null &&
               StringValue(item["$ref"]) is { } pointer &&
               JsonPointers.IsLocal(pointer) &&
               seen.Add(pointer) &&
               JsonPointers.Resolve(document, pointer) is JsonObject next)
        {
            item = next;
        }

        return item is not null &&
            ((item["type"] is JsonArray types && types.Any(static entry => StringValue(entry) == "null")) ||
                (item["nullable"] is JsonValue flag &&
                    flag.TryGetValue<bool>(out var nullable) &&
                    nullable));
    }

    /// <summary>
    /// A parameter is typed by its own <c>schema</c> or by the schema of the media type its
    /// <c>content</c> selects; the loader skips a media type that is not an object, so a map that
    /// offers no schema types nothing and the client declares <c>string?</c> with no content type.
    /// A parameter with neither key is the same absence said out loud.
    /// </summary>
    private static void CheckParameterContent(
        string where,
        string name,
        JsonObject parameter,
        JsonObject document,
        List<LintFinding> findings)
    {
        if (parameter["content"] is not JsonObject map)
        {
            if (parameter.ContainsKey("content") && parameter["content"] is not null)
            {
                findings.Error($"{where}: parameter '{name}' content is not an object");
            }
            else
            {
                findings.Warning($"{where}: parameter '{name}' has neither 'schema' nor 'content'");
            }

            return;
        }

        var typed = false;
        foreach (var (mediaType, media) in map)
        {
            if (MediaTarget(document, media) is not { } entry)
            {
                findings.Error($"{where}: parameter '{name}' media type '{mediaType}' is not an object");
                continue;
            }

            typed |= entry.ContainsKey("schema");
        }

        if (!typed)
        {
            findings.Warning($"{where}: parameter '{name}' has 'content' but no schema to read");
        }
    }

    /// <summary>
    /// The media type an entry describes, following a local <c>$ref</c> the way the loader's
    /// <c>SelectMedia</c> does, or <see langword="null"/> when the entry is not an object.
    /// </summary>
    private static JsonObject? MediaTarget(JsonObject document, JsonNode? media)
    {
        var current = media;
        for (var depth = 0; depth < 8; depth++)
        {
            if (current is not JsonObject entry)
            {
                return null;
            }

            if (StringValue(entry["$ref"]) is not { } reference ||
                JsonPointers.Resolve(document, reference) is not { } target)
            {
                return entry;
            }

            current = target;
        }

        return current as JsonObject;
    }

    /// <summary>
    /// A path parameter is a member of the route, so the loader fills the placeholder that carries
    /// its name wherever the placeholder sits — <c>{id}</c> and <c>{id}.json</c> both count — and
    /// synthesizes a string for the rest; a declaration naming anything else is dropped. Template
    /// names are case-sensitive, so a near miss is named rather than matched.
    /// </summary>
    private static void CheckPathParameterNames(
        string where,
        string path,
        List<JsonObject> parameters,
        List<LintFinding> findings)
    {
        var placeholders = RouteTemplate.Names(path).ToList();

        foreach (var parameter in parameters)
        {
            if (StringValue(parameter["in"]) != "path" ||
                StringValue(parameter["name"]) is not { } name ||
                placeholders.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            var near = placeholders.FirstOrDefault(
                placeholder => placeholder.Equals(name, StringComparison.OrdinalIgnoreCase));
            var hint = near is null ? "" : $"; '{near}' differs only in case";
            findings.Warning($"{where}: path parameter '{name}' matches no placeholder segment in the path{hint}");
        }
    }

    private static void CheckQueryStringConflict(
        string where,
        List<JsonObject> pathParameters,
        List<JsonObject> operationParameters,
        List<LintFinding> findings)
    {
        // The loader replaces a path-level parameter with an operation-level one of the same
        // name and location, so counting the two lists apart would read one declaration as two.
        var merged = MergeParameters(pathParameters, operationParameters);
        var hasQuery = HasLocation(merged, "query");
        var queryStrings = CountLocation(merged, "querystring");

        if (hasQuery && queryStrings > 0)
        {
            findings.Error($"{where}: query and querystring parameters cannot be combined");
        }

        if (queryStrings > 1)
        {
            findings.Error($"{where}: at most one querystring parameter is allowed");
        }

        CheckDuplicates(where, operationParameters, findings);
    }

    /// <summary>
    /// The parameters an operation sends: its path-level list with the operation's own entry
    /// replacing one of the same name and location, as <c>SpecLoader.Merge</c> does.
    /// </summary>
    private static List<JsonObject> MergeParameters(
        List<JsonObject> pathParameters,
        List<JsonObject> operationParameters)
    {
        var merged = new List<JsonObject>(pathParameters);
        foreach (var parameter in operationParameters)
        {
            if (StringValue(parameter["name"]) is not { } name ||
                StringValue(parameter["in"]) is not { } location)
            {
                merged.Add(parameter);
                continue;
            }

            var index = merged.FindIndex(
                existing => StringValue(existing["name"]) == name && StringValue(existing["in"]) == location);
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

    private static void CheckDuplicates(string where, List<JsonObject> parameters, List<LintFinding> findings)
    {
        var seen = new HashSet<(string Name, string Location)>();
        foreach (var parameter in parameters)
        {
            if (StringValue(parameter["name"]) is not { } name ||
                StringValue(parameter["in"]) is not { } location)
            {
                continue;
            }

            if (!seen.Add((name, location)))
            {
                findings.Error($"{where}: duplicate {location} parameter '{name}'");
            }
        }
    }

    private static bool HasLocation(List<JsonObject> parameters, string location) =>
        CountLocation(parameters, location) > 0;

    private static int CountLocation(List<JsonObject> parameters, string location) =>
        parameters.Count(parameter => StringValue(parameter["in"]) == location);

    private static void CheckRefs(
        JsonObject root,
        string where,
        JsonNode? node,
        List<LintFinding> findings,
        HashSet<string> reported,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var (key, value) in item.ToList())
                {
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key) || key is "callbacks" or "webhooks"))
                    {
                        continue;
                    }

                    if (!schemaNames && key == "$ref")
                    {
                        CheckRef(root, $"{where}/$ref", value, findings, reported);
                        continue;
                    }

                    CheckRefs(
                        root,
                        $"{where}/{key}",
                        value,
                        findings,
                        reported,
                        !schemaNames && SchemaMapKeys.Contains(key));
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    CheckRefs(root, $"{where}[{index}]", array[index], findings, reported, schemaNames);
                }

                break;
        }
    }

    private static void CheckRef(
        JsonObject root,
        string where,
        JsonNode? node,
        List<LintFinding> findings,
        HashSet<string> reported)
    {
        if (node is not JsonValue value || !value.TryGetValue<string>(out var reference))
        {
            findings.Error($"{where}: $ref is not a string");
            return;
        }

        if (!reported.Add(reference))
        {
            return;
        }

        if (!JsonPointers.IsLocal(reference))
        {
            findings.Warning($"{where}: external $ref '{reference}' is not resolved");
        }
        else if (JsonPointers.Resolve(root, reference) is null)
        {
            findings.Error($"{where}: $ref '{reference}' does not resolve");
        }
    }

    private static void CheckUnsupported(
        JsonObject document,
        JsonNode? node,
        string where,
        List<LintFinding> findings,
        UnionSites unions,
        HashSet<string> modelBases,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                if (!schemaNames)
                {
                    // A union some schema derives from is the base of a hierarchy: the class is
                    // written for it, so the union is represented. So is a union whose members are
                    // the subtypes of one discriminated base: it is typed as that base. Neither
                    // maps to JsonElement.
                    var unionMapsToJsonElement = !modelBases.Contains(where) &&
                        !UnionNamesADiscriminatedBase(item, document);
                    if (unionMapsToJsonElement && item.ContainsKey("oneOf"))
                    {
                        unions.Add("oneOf", ShapeOf(item["oneOf"]), shapeInSingle: false, where);
                    }

                    if (unionMapsToJsonElement && item.ContainsKey("anyOf"))
                    {
                        unions.Add("anyOf", ShapeOf(item["anyOf"]), shapeInSingle: false, where);
                    }

                    if (unionMapsToJsonElement && item["type"] is JsonArray types)
                    {
                        // A repeated name is still one type: the loader reads the set, so it is not a union.
                        var names = types
                            .Select(static type => type is JsonValue value && value.TryGetValue<string>(out var name)
                                ? name
                                : null)
                            .Where(static name => name is not null and not "null")
                            .Distinct(StringComparer.Ordinal)
                            .ToList();
                        if (names.Count > 1)
                        {
                            unions.Add(
                                "type union",
                                string.Join(", ", names),
                                shapeInSingle: true,
                                where);
                        }
                    }
                }

                foreach (var (key, value) in item)
                {
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key) || key is "callbacks" or "webhooks"))
                    {
                        continue;
                    }

                    CheckUnsupported(
                        document,
                        value,
                        $"{where}/{key}",
                        findings,
                        unions,
                        modelBases,
                        !schemaNames && SchemaMapKeys.Contains(key));
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    CheckUnsupported(
                        document,
                        array[index],
                        $"{where}[{index}]",
                        findings,
                        unions,
                        modelBases,
                        schemaNames);
                }

                break;
        }
    }

    /// <summary>
    /// Collects union positions by shape instead of reporting each one, so a document that spells the
    /// same union a thousand times says so on one line. A shape seen once keeps the pointer-only
    /// message every union produced before.
    /// </summary>
    private sealed class UnionSites
    {
        private readonly Dictionary<string, Site> _byKey = new(StringComparer.Ordinal);
        private readonly List<string> _order = [];

        public void Add(string kind, string shape, bool shapeInSingle, string where)
        {
            var key = $"{kind}\u0000{shape}";
            if (!_byKey.TryGetValue(key, out var site))
            {
                site = new Site(kind, shape, shapeInSingle);
                _byKey[key] = site;
                _order.Add(key);
            }

            site.Places.Add(where);
        }

        /// <summary>One line per shape, in the order the walk first met it.</summary>
        public void Flush(List<LintFinding> findings)
        {
            foreach (var key in _order)
            {
                var site = _byKey[key];
                var text = site.Places.Count == 1
                    ? $"{site.Kind}{(site.ShapeInSingle ? $" [{site.Shape}]" : string.Empty)} maps to JsonElement"
                    : $"{site.Kind} [{site.Shape}] maps to JsonElement at {site.Places.Count} positions";
                findings.Warning($"{site.Places[0]}: {text}");
            }
        }

        private sealed class Site(string kind, string shape, bool shapeInSingle)
        {
            public string Kind { get; } = kind;

            public string Shape { get; } = shape;

            public bool ShapeInSingle { get; } = shapeInSingle;

            public List<string> Places { get; } = [];
        }
    }

    /// <summary>How many members of a union one collapsed line names before it stops listing them.</summary>
    private const int UnionShapeMemberLimit = 4;

    /// <summary>The members of a union as short text: a type by its name, a reference by <c>ref</c>,
    /// a schema with properties by <c>object</c> and an array by <c>array</c>.</summary>
    private static string ShapeOf(JsonNode? members)
    {
        if (members is not JsonArray array)
        {
            return "?";
        }

        var names = array.Select(MemberShape).ToList();
        return names.Count <= UnionShapeMemberLimit
            ? string.Join(", ", names)
            : $"{string.Join(", ", names.Take(UnionShapeMemberLimit))}, …";
    }

    private static string MemberShape(JsonNode? member)
    {
        if (member is not JsonObject schema)
        {
            return "?";
        }

        // Naming the target would make almost every reference its own shape: a document with a
        // thousand unions would still print a thousand lines.
        if (schema["$ref"] is JsonValue reference && reference.TryGetValue<string>(out _))
        {
            return "ref";
        }

        if (schema["type"] is JsonValue type && type.TryGetValue<string>(out var typeName))
        {
            return typeName;
        }

        if (schema["type"] is JsonArray types)
        {
            var names = types
                .Select(static type => type is JsonValue value && value.TryGetValue<string>(out var name)
                    ? name
                    : null)
                .Where(static name => name is not null)
                .ToList();
            return names.Count == 0 ? "?" : string.Join("|", names);
        }

        return schema["properties"] is JsonObject ? "object"
            : schema["items"] is not null ? "array"
            : "?";
    }

    /// <summary>
    /// The pointers of the <c>components.schemas</c> entries that another schema names as its first
    /// <c>allOf</c> base: the polymorphic roots. Their class is written and their subtypes are
    /// listed, so a union beside them describes a hierarchy rather than an unrepresentable payload.
    /// </summary>
    private static HashSet<string> ModelBases(JsonObject document)
    {
        var pointers = new HashSet<string>(StringComparer.Ordinal);
        if (document["components"] is not JsonObject components ||
            components["schemas"] is not JsonObject schemas)
        {
            return pointers;
        }

        foreach (var (_, node) in schemas)
        {
            if (node is JsonObject schema && FirstBaseReference(schema) is { } reference)
            {
                pointers.Add($"$/components/schemas/{SpecLoader.RefName(reference)}");
            }
        }

        return pointers;
    }

    /// <summary>
    /// The reference the loader would take as the schema's base: its own <c>$ref</c>, otherwise the
    /// first one found in <c>allOf</c> order, descending a part's own <c>allOf</c> first — the rule
    /// <see cref="SpecLoader"/> applies in <c>ReadSchema</c> and <c>ReadAllOfPart</c>.
    /// </summary>
    private static string? FirstBaseReference(JsonObject schema)
    {
        if (StringValue(schema["$ref"]) is { } own)
        {
            return own;
        }

        if (schema["allOf"] is not JsonArray parts)
        {
            return null;
        }

        foreach (var part in parts)
        {
            if (part is not JsonObject item)
            {
                continue;
            }

            if (StringValue(item["$ref"]) is { } composed)
            {
                return composed;
            }

            if (item["allOf"] is JsonArray && FirstBaseReference(item) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>
    /// True when a union names one class the generator can carry: every member is a reference to a
    /// component schema, and those schemas share a base that declares a discriminator, so the
    /// generated converter builds the subtype from the property's value. The loader's rule; see
    /// <see cref="Spec.UnionBase"/>.
    /// </summary>
    private static bool UnionNamesADiscriminatedBase(JsonObject union, JsonObject document)
    {
        JsonArray? members = null;
        if (union.TryGetPropertyValue("oneOf", out var oneOf))
        {
            members = oneOf as JsonArray;
        }
        else if (union.TryGetPropertyValue("anyOf", out var anyOf))
        {
            members = anyOf as JsonArray;
        }

        if (members is null || members.Count == 0)
        {
            return false;
        }

        List<string>? common = null;
        foreach (var member in members)
        {
            if (member is not JsonObject schema || FirstBaseReference(schema) is not { } reference)
            {
                return false;
            }

            var candidates = DiscriminatedBases(reference, document);
            if (candidates.Count == 0)
            {
                return false;
            }

            common = common is null
                ? candidates
                : common.Where(candidates.Contains).ToList();
            if (common.Count == 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The discriminated bases of the schema a reference names, nearest first. Empty when the
    /// reference does not resolve to a component schema, which leaves the union unrepresentable.
    /// </summary>
    private static List<string> DiscriminatedBases(string reference, JsonObject document)
    {
        var bases = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = reference;
        while (current is not null && seen.Add(current))
        {
            if (JsonPointers.Resolve(document, current) is not JsonObject schema)
            {
                return [];
            }

            if (schema["discriminator"] is JsonObject discriminator &&
                StringValue(discriminator["propertyName"]) is { Length: > 0 })
            {
                bases.Add(SpecLoader.RefName(current));
            }

            current = FirstBaseReference(schema);
        }

        return bases;
    }

    private static void CheckServers(JsonObject document, List<LintFinding> findings, string? baseUrl)
    {
        var missing = baseUrl is null
            ? "no absolute servers[0].url; the client is generated without a default base URL"
            : $"no absolute servers[0].url; the base URL falls back to {baseUrl}";

        if (!document.TryGetPropertyValue("servers", out var node) || node is null)
        {
            findings.Warning(missing);
            return;
        }

        if (node is not JsonArray servers)
        {
            findings.Error("servers is not an array");
            return;
        }

        if (servers.Count == 0)
        {
            findings.Warning(missing);
            return;
        }

        if (servers[0] is not JsonObject server)
        {
            findings.Error("servers[0] is not an object");
            return;
        }

        if (StringValue(server["url"]) is not { Length: > 0 } declared)
        {
            findings.Warning(missing);
            return;
        }

        // OpenAPI requires a string default for every server variable, and the loader replaces
        // nothing else, so a hole in an otherwise absolute URL would reach the caller.
        if (UnfilledDefault(declared, server) is { } defect)
        {
            findings.Error(defect);
            return;
        }

        var substituted = SpecLoader.SubstituteServerVariables(
            declared,
            JsonSerializer.SerializeToElement(server));

        // Only a default that itself spells another {variable} gets this far.
        if (substituted.IndexOf('{') >= 0 || substituted.IndexOf('}') >= 0)
        {
            findings.Error("servers[0].url still carries a template variable after substitution");
            return;
        }

        if (SpecLoader.IsHttpUrl(substituted, out _) ||
            ResolvesAgainstSelf(document, substituted))
        {
            // A base URL is combined with an operation path, so a query or fragment cannot survive:
            // the loader keeps the host and path and says so rather than dropping the rest silently.
            if (DroppedServerUrlTail(substituted) is { } tail)
            {
                findings.Warning(
                    $"servers[0].url carries {tail}; the base URL keeps the host and path only");
            }

            return;
        }

        findings.Warning(
            Uri.TryCreate(substituted, UriKind.Absolute, out _)
                ? baseUrl is null
                    ? "servers[0].url is not an http or https URL; the client is generated without a default base URL"
                    : $"servers[0].url is not an http or https URL; the base URL falls back to {baseUrl}"
                : baseUrl is null
                    ? "servers[0].url is relative; it is resolved against an absolute $self, " +
                      "otherwise the client is generated without a default base URL"
                    : "servers[0].url is relative; it is resolved against an absolute $self, " +
                      $"otherwise the base URL falls back to {baseUrl}");
    }

    /// <summary>
    /// Names the query and fragment a usable server URL carries, if any: neither survives a base
    /// URL that an operation path is appended to.
    /// </summary>
    private static string? DroppedServerUrlTail(string url)
    {
        var query = url.IndexOf('?') >= 0;
        var fragment = url.IndexOf('#') >= 0;

        return (query, fragment) switch
        {
            (true, true) => "a query and a fragment",
            (true, false) => "a query",
            (false, true) => "a fragment",
            _ => null,
        };
    }

    /// <summary>
    /// Names the first <c>{variable}</c> the substitution cannot fill, whether the variable is
    /// undeclared, carries no <c>default</c>, or carries one that is not a string.
    /// </summary>
    private static string? UnfilledDefault(string url, JsonObject server)
    {
        var variables = server["variables"] as JsonObject;

        for (var start = url.IndexOf('{'); start >= 0; start = url.IndexOf('{', start))
        {
            var end = url.IndexOf('}', start + 1);
            if (end < 0)
            {
                return null;
            }

            var name = url[(start + 1)..end];
            var variable = variables?[name] as JsonObject;
            if (variable?["default"] is not { } value)
            {
                return $"servers[0].variables.{name}.default is missing";
            }

            if (StringValue(value) is null)
            {
                return $"servers[0].variables.{name}.default is not a string";
            }

            start = end;
        }

        return null;
    }

    private static bool ResolvesAgainstSelf(JsonObject document, string url) =>
        StringValue(document["$self"]) is { } self &&
        Uri.TryCreate(self, UriKind.Absolute, out var documentUri) &&
        Uri.TryCreate(documentUri, url, out var resolved) &&
        SpecLoader.IsHttp(resolved);

    private static void CheckWebhooks(JsonObject document, List<LintFinding> findings)
    {
        if (document["webhooks"] is not { } webhooks)
        {
            return;
        }

        if (webhooks is JsonObject { Count: > 0 })
        {
            findings.Warning("webhooks are not generated as client operations");
        }
        else if (webhooks is not JsonObject)
        {
            findings.Error("webhooks is not an object");
        }
    }

    /// <summary>
    /// JSON Schema 2020-12 dropped <c>nullable</c>, so a 3.1 document still carrying it describes
    /// the opposite of what its author meant. Where the sibling <c>type</c> is a plain string the
    /// two spellings can be exchanged without guessing, and the walk continues below a converted
    /// schema so a nullable child of a nullable object is repaired too. It starts at the document
    /// rather than at <c>components.schemas</c>: a parameter, a request body and an inline response
    /// carry the same keyword, and a component-only walk left those for the loader to read as written.
    /// </summary>
    private static void ConvertNullable(JsonObject document, List<LintFinding> findings)
    {
        if (SpecDocument.VersionText(document["openapi"]) is not { } version ||
            !(version.StartsWith("3.1", StringComparison.Ordinal) ||
                version.StartsWith("3.2", StringComparison.Ordinal)))
        {
            return;
        }

        ConvertNullable(document, "#", findings);
    }

    private static void ConvertNullable(JsonNode? node, string where, List<LintFinding> findings, bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                if (!schemaNames &&
                    item["nullable"] is JsonValue flag &&
                    flag.TryGetValue<bool>(out var nullable) &&
                    nullable &&
                    item["type"] is JsonValue typeValue &&
                    typeValue.TryGetValue<string>(out var type) &&
                    type is not "null")
                {
                    item.Remove("nullable");
                    item["type"] = new JsonArray(JsonValue.Create(type), JsonValue.Create("null"));
                    findings.Fixed($"{where}: nullable rewritten as type [{type}, null]");
                }

                foreach (var (key, value) in item.ToList())
                {
                    // Callbacks and webhooks are warned about and never generated, so a nullable in
                    // one is not a repair the run could honour; an extension and a payload are data.
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) ||
                            IsExtension(key) ||
                            key is "callbacks" or "webhooks"))
                    {
                        continue;
                    }

                    ConvertNullable(value, $"{where}/{key}", findings, !schemaNames && SchemaMapKeys.Contains(key));
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    ConvertNullable(array[index], $"{where}[{index}]", findings, schemaNames);
                }

                break;
        }
    }

    private static string? StringValue(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}