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
    /// <c>prefixItems</c> holds one schema per position, so each entry is a schema too.
    /// </summary>
    private static readonly HashSet<string> SchemaChildKeys =
        new(StringComparer.Ordinal) { "items", "prefixItems", "not", "allOf", "anyOf", "oneOf" };

    public static LintReport Analyze(
        JsonObject document,
        bool fix = false,
        string? fallbackBaseUrl = null)
    {
        var findings = new List<LintFinding>();

        CheckVersion(document, findings);
        CheckSchemaDialect(document, findings);
        CheckInfo(document, findings);
        CheckSchemas(document, findings);
        CheckBooleanSchemas(document, findings);
        CheckSchemaKeywords(document, findings);
        CheckNullableFlags(document, "#", findings);
        CheckPaths(document, findings);
        CheckComponentCallbacks(document, findings);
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
            findings.Add(SpecDocument.VersionText(document["swagger"]) is { Length: > 0 } swagger
                ? new LintFinding.SwaggerVersion(swagger)
                : new LintFinding.VersionMissing());
            return;
        }

        if (!SpecDocument.IsSupportedVersion(version))
        {
            findings.Add(new LintFinding.VersionUnsupported(version));
        }
    }

    /// <summary>
    /// A 3.1 or 3.2 document may declare the JSON Schema dialect its schemas are written in. The
    /// loader reads one vocabulary — JSON Schema 2020-12 and the OpenAPI base dialects built on it —
    /// so a dialect it does not implement is reported once at the document, rather than every schema
    /// being typed with keywords the document gave another meaning to.
    /// </summary>
    private static void CheckSchemaDialect(JsonObject document, List<LintFinding> findings)
    {
        if (!document.TryGetPropertyValue("jsonSchemaDialect", out _))
        {
            return;
        }

        if (SpecDocument.SchemaDialect(document) is not { } dialect)
        {
            findings.Add(new LintFinding.SchemaDialectNotAString());
            return;
        }

        if (!SpecDocument.ImplementsSchemaDialect(dialect))
        {
            findings.Add(new LintFinding.SchemaDialectNotImplemented(dialect));
        }
    }

    private static void CheckInfo(JsonObject document, List<LintFinding> findings)
    {
        if (document["info"] is not JsonObject info)
        {
            findings.Add(new LintFinding.InfoBlockMissing());
            return;
        }

        if (StringValue(info["title"]) is not { Length: > 0 })
        {
            findings.Add(new LintFinding.InfoTitleMissing());
        }

        if (StringValue(info["version"]) is not { Length: > 0 })
        {
            findings.Add(new LintFinding.InfoVersionMissing());
        }
    }

    private static void CheckSchemas(JsonObject document, List<LintFinding> findings)
    {
        if (!document.ContainsKey("components"))
        {
            findings.Add(new LintFinding.SchemasMissing());
            return;
        }

        // A present null is a shape error rather than an absent block: the loader dereferences
        // this key, so the two readings would differ in outcome.
        if (document["components"] is not JsonObject components)
        {
            findings.Add(new LintFinding.ComponentsNotAnObject());
            return;
        }

        if (!components.ContainsKey("schemas"))
        {
            findings.Add(new LintFinding.SchemasMissing());
            return;
        }

        if (components["schemas"] is not JsonObject schemas)
        {
            findings.Add(new LintFinding.SchemasNotAnObject());
            return;
        }

        var types = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (name, node) in schemas)
        {
            if (node is not JsonObject && !IsBoolean(node))
            {
                findings.Add(new LintFinding.ComponentSchemaNotAnObject(name));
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
                findings.Add(new LintFinding.SchemaNamesCollide(type, owners));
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
                    // An extension is not read at all, and a payload's members are data; a
                    // webhook's operations are read like a path's, so a schema in one is checked.
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key)))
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
                findings.Add(new LintFinding.BooleanSchemaInOpenApi30(where));
            }
            else if (node is JsonValue value && value.TryGetValue<bool>(out var accepted) && !accepted)
            {
                findings.Add(new LintFinding.FalseSchemaAcceptsNoValue(where));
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

                    if (key == "items" && ClosedTuple(schema))
                    {
                        // A tuple's `items: false` forbids elements past the typed positions, which
                        // the generated record expresses by declaring no tail.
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
    /// True when a schema types its positions and closes the array there: its <c>prefixItems</c> list
    /// is non-empty and its <c>items</c> is the false schema. The generated record reads such a schema
    /// as a positional type with no tail, so nothing is left for a warning about an unexpressible
    /// value.
    /// </summary>
    private static bool ClosedTuple(JsonObject schema) =>
        schema["prefixItems"] is JsonArray positions &&
        positions.Count > 0 &&
        IsBoolean(schema["items"]) &&
        schema["items"] is JsonValue value &&
        value.TryGetValue<bool>(out var accepted) &&
        !accepted;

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
                    findings.Add(new LintFinding.NullableNotBoolean(where));
                }

                foreach (var (key, value) in item)
                {
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key)))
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
                    // An extension and a payload are data, not schema positions; a webhook's
                    // operations are read like a path's, so a keyword in one is checked.
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key)))
                    {
                        continue;
                    }

                    if (!schemaNames && key is "schema" or "itemSchema")
                    {
                        if (child is JsonObject || IsBoolean(child))
                        {
                            CheckSchemaKeyword(child, $"{where}/{key}", findings);
                        }
                        else if (key == "schema")
                        {
                            findings.Add(new LintFinding.SchemaKeywordNotAnObject(where));
                        }
                        else
                        {
                            findings.Add(new LintFinding.ItemSchemaNotASchema(where));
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

        CheckSchemaShapes(schema, where, findings);
        CheckSchemaChildren(schema, where, findings);
    }

    /// <summary>
    /// The keywords this object holds itself. The loader reads a discriminator only as an object, a
    /// properties only as a map, a required only as an array of strings, a readOnly or writeOnly only
    /// as a boolean and an enum only as an array, so any other shape would drop the polymorphism, the
    /// member, the remark or the allowed values with nothing printed.
    /// </summary>
    private static void CheckSchemaShapes(JsonObject schema, string where, List<LintFinding> findings)
    {
        if (schema.TryGetPropertyValue("type", out var type) && !IsTypeName(type))
        {
            findings.Add(new LintFinding.TypeNotAName(where));
        }

        if (schema.TryGetPropertyValue("items", out var items) &&
            items is not JsonObject &&
            !IsBoolean(items))
        {
            findings.Add(new LintFinding.ItemsNotASchema(where));
        }

        if (schema.TryGetPropertyValue("discriminator", out var discriminator) &&
            discriminator is not JsonObject)
        {
            findings.Add(new LintFinding.DiscriminatorNotAnObject(where));
        }

        if (schema.TryGetPropertyValue("properties", out var properties) && properties is not JsonObject)
        {
            findings.Add(new LintFinding.PropertiesNotAnObject(where));
        }

        if (schema.TryGetPropertyValue("required", out var required) && !IsNameList(required))
        {
            findings.Add(new LintFinding.RequiredNotNames(where));
        }

        if (schema.TryGetPropertyValue("readOnly", out var readOnly) && !IsBoolean(readOnly))
        {
            findings.Add(new LintFinding.ReadOnlyNotBoolean(where));
        }

        if (schema.TryGetPropertyValue("writeOnly", out var writeOnly) && !IsBoolean(writeOnly))
        {
            findings.Add(new LintFinding.WriteOnlyNotBoolean(where));
        }

        if (schema.TryGetPropertyValue("enum", out var allowed) && allowed is not JsonArray)
        {
            findings.Add(new LintFinding.EnumNotAnArray(where));
        }
    }

    /// <summary>
    /// The members and composition keywords that hold a schema of their own, checked at the pointer
    /// each one sits at. A payload's members are data and are left alone, and a name map's members
    /// are names, so only a schema-shaped member is descended into.
    /// </summary>
    private static void CheckSchemaChildren(JsonObject schema, string where, List<LintFinding> findings)
    {
        foreach (var (key, child) in schema)
        {
            if (PayloadKeys.Contains(key))
            {
                continue;
            }

            if (SchemaMapKeys.Contains(key))
            {
                CheckSchemaMembers(child, new NameMapWalk(key, where, findings));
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

    /// <summary>One name map's members: each is a schema or an error, never a payload.</summary>
    private static void CheckSchemaMembers(JsonNode? child, NameMapWalk walk)
    {
        if (child is not JsonObject members)
        {
            return;
        }

        foreach (var (name, member) in members)
        {
            if (member is JsonObject || IsBoolean(member))
            {
                CheckSchemaKeyword(member, $"{walk.Where}/{walk.Key}/{name}", walk.Findings);
            }
            else
            {
                walk.Findings.Add(new LintFinding.SchemaMemberNotAnObject(walk.Where, walk.Key, name));
            }
        }
    }

    /// <summary>One name map, the pointer it sits at, and the list its findings go to.</summary>
    private sealed record NameMapWalk(string Key, string Where, List<LintFinding> Findings);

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
                    findings.Add(new LintFinding.SchemaListItemNotAnObject(where, index));
                }
            }

            return;
        }

        findings.Add(new LintFinding.SchemaPartNotAnObject(where));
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
            findings.Add(new LintFinding.PathsMissing());
            return;
        }

        // As with components, a present null is a shape error, not an absent block.
        if (document["paths"] is not JsonObject paths)
        {
            findings.Add(new LintFinding.PathsNotAnObject());
            return;
        }

        // Members of one cycle reach it through different paths, so the set of pointers a walk
        // followed names the cycle itself; the first walk reports it and the rest stay quiet.
        var walk = new PathWalk(document, findings, new HashSet<string>(StringComparer.Ordinal));
        foreach (var (path, node) in paths)
        {
            // The Paths Object accepts extensions beside its paths.
            if (!IsExtension(path))
            {
                CheckPath(path, node, walk);
            }
        }
    }

    /// <summary>
    /// What every path of one document is checked against, threaded through the steps so that each
    /// of them takes no more than the three parameters a method may carry.
    /// </summary>
    private sealed record PathWalk(
        JsonObject Document,
        List<LintFinding> Findings,
        HashSet<string> ReportedLoops);

    /// <summary>One path item, resolved and read, and the walk it belongs to.</summary>
    private sealed record PathCheck(
        string Path,
        JsonObject Item,
        List<JsonObject> Parameters,
        PathWalk Walk);

    /// <summary>One path's key and item, and then the item's four parts.</summary>
    private static void CheckPath(string path, JsonNode? node, PathWalk walk)
    {
        // Every member is a path template, and a template begins with '/'. A key that does not
        // would become a folder, a route constant and a request URL the document never described,
        // so it is refused instead.
        if (!path.StartsWith('/'))
        {
            walk.Findings.Add(new LintFinding.PathTemplateNotRooted(path));
            return;
        }

        if (node is not JsonObject item)
        {
            walk.Findings.Add(new LintFinding.PathItemNotAnObject(path));
            return;
        }

        CheckPathItemRef(path, item, walk.Document, walk.Findings, walk.ReportedLoops);

        // A path item reached through $ref is checked as the loader reads it: the target's members
        // with the referring object's own members winning.
        var resolved = ResolvePathItem(item, walk.Document);
        var parameters = CheckParameters(
            path,
            Parameters(resolved, path, walk.Findings),
            walk.Document,
            walk.Findings);
        CheckPathParameterNames(path, path, parameters, walk.Findings);
        CheckDuplicates(path, parameters, walk.Findings);

        var check = new PathCheck(path, resolved, parameters, walk);
        CheckPathServers(check);
        CheckPathOperations(check);
        CheckAdditionalOperations(check);
    }

    /// <summary>
    /// A path item's own <c>servers</c>. A list is read as the base URL its operations send to, so
    /// only a value that is not a list is reported.
    /// </summary>
    private static void CheckPathServers(PathCheck check)
    {
        if (check.Item["servers"] is not { } pathServers)
        {
            return;
        }

        if (pathServers is not JsonArray)
        {
            check.Walk.Findings.Add(new LintFinding.ServersNotAnArray(check.Path));
        }
    }

    /// <summary>The item's fixed method fields, read as operations and named when they are not.</summary>
    private static void CheckPathOperations(PathCheck check)
    {
        foreach (var (verb, operationNode) in check.Item)
        {
            if (SpecLoader.Verbs.Contains(verb))
            {
                CheckOperation(
                    check.Path,
                    verb.ToLowerInvariant(),
                    operationNode,
                    check.Parameters,
                    check.Walk.Document,
                    check.Walk.Findings);
                continue;
            }

            // A path item holds only its fixed fields, the methods among them, and
            // additionalOperations for a method that has no fixed field. Anything else is not read,
            // so a key carrying an operation is named rather than dropped.
            if (!PathItemFields.Contains(verb) && !IsExtension(verb))
            {
                check.Walk.Findings.Add(new LintFinding.PathItemFieldUnknown(check.Path, verb));
            }
        }
    }

    /// <summary>
    /// The methods 3.2 lets a path item carry beside its fixed fields. The key is sent as the method,
    /// and <c>HttpMethod</c> refuses a token it cannot carry, so an operation generated from one
    /// would throw on its first call; a repeated verb and an untokenizable name are both named.
    /// </summary>
    private static void CheckAdditionalOperations(PathCheck check)
    {
        if (!check.Item.TryGetPropertyValue("additionalOperations", out var additionalNode) ||
            additionalNode is null)
        {
            return;
        }

        if (additionalNode is not JsonObject additional)
        {
            check.Walk.Findings.Add(new LintFinding.AdditionalOperationsNotAnObject(check.Path));
            return;
        }

        foreach (var (method, operationNode) in additional)
        {
            if (SpecLoader.Verbs.Contains(method))
            {
                check.Walk.Findings.Add(
                    new LintFinding.AdditionalOperationRepeatsMethod(check.Path, method));
                continue;
            }

            if (!SpecLoader.IsMethodToken(method))
            {
                check.Walk.Findings.Add(
                    new LintFinding.AdditionalOperationNotAToken(check.Path, method));
                continue;
            }

            CheckOperation(
                check.Path,
                method,
                operationNode,
                check.Parameters,
                check.Walk.Document,
                check.Walk.Findings);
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
                    findings.Add(new LintFinding.PathItemRefLoops(path, reference));
                }

                return;
            }

            if (JsonPointers.Resolve(document, reference) is not { } target)
            {
                return;
            }

            if (target is not JsonObject targetItem)
            {
                findings.Add(new LintFinding.PathItemRefNotAnObject(path, reference));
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
            findings.Add(new LintFinding.OperationNotAnObject(where));
            return;
        }

        var effectiveParameters = CheckParameters(where, Parameters(operation, where, findings), document, findings);
        CheckPathParameterNames(where, path, effectiveParameters, findings);
        CheckResponses(where, operation, document, findings);
        CheckRequestBody(where, operation, document, findings);
        CheckQueryStringConflict(where, pathParameters, effectiveParameters, findings);

        CheckCallbacks(where, operation, document, findings);

        // An operation's own servers are read as the base URL it sends to, so only a value that is
        // not a list is reported.
        if (operation["servers"] is { } operationServers && operationServers is not JsonArray)
        {
            findings.Add(new LintFinding.ServersNotAnArray(where));
        }
    }

    /// <summary>
    /// The <c>callbacks</c> map an operation declares. A callback the document writes in place is
    /// read as the deliveries it describes, since the server's payload is typed from them; one
    /// written as a <c>$ref</c> is checked where the component is written, so the same delivery is
    /// not reported once per operation that names it.
    /// </summary>
    private static void CheckCallbacks(
        string where,
        JsonObject operation,
        JsonObject document,
        List<LintFinding> findings)
    {
        if (!operation.TryGetPropertyValue("callbacks", out var node) || node is null)
        {
            return;
        }

        if (node is not JsonObject callbacks)
        {
            findings.Add(new LintFinding.CallbacksNotAnObject(where));
            return;
        }

        foreach (var (name, entry) in callbacks)
        {
            if (IsExtension(name))
            {
                continue;
            }

            if (entry is not JsonObject callback)
            {
                findings.Add(new LintFinding.CallbackNotAnObject(where, name));
                continue;
            }

            if (!callback.ContainsKey("$ref"))
            {
                CheckCallbackDeliveries($"{where} callback {name}", callback, document, findings);
            }
        }
    }

    /// <summary>
    /// The <c>callbacks</c> components a document shares between operations, checked where they are
    /// written so a callback named by several operations is read once.
    /// </summary>
    private static void CheckComponentCallbacks(JsonObject document, List<LintFinding> findings)
    {
        if (document["components"] is not JsonObject components ||
            components["callbacks"] is not JsonObject callbacks)
        {
            return;
        }

        foreach (var (name, node) in callbacks)
        {
            if (IsExtension(name))
            {
                continue;
            }

            if (node is not JsonObject callback)
            {
                findings.Add(new LintFinding.CallbackNotAnObject("#/components/callbacks", name));
                continue;
            }

            if (!callback.ContainsKey("$ref"))
            {
                CheckCallbackDeliveries($"#/components/callbacks/{name}", callback, document, findings);
            }
        }
    }

    /// <summary>
    /// One callback's deliveries: each runtime expression maps to a path item, and the item's
    /// operations are read like any other — their parameters, body and responses — since the payload
    /// the server sends is typed from them. An operation is named by its expression, which is the
    /// route the server delivers to.
    /// </summary>
    private static void CheckCallbackDeliveries(
        string site,
        JsonObject callback,
        JsonObject document,
        List<LintFinding> findings)
    {
        foreach (var (expression, node) in callback)
        {
            if (IsExtension(expression))
            {
                continue;
            }

            if (node is not JsonObject pathItem)
            {
                findings.Add(new LintFinding.CallbackDeliveryNotAnObject(site, expression));
                continue;
            }

            var resolved = ResolvePathItem(pathItem, document);
            var parameters = CheckParameters(expression, Parameters(resolved, expression, findings), document, findings);
            foreach (var (verb, operationNode) in resolved)
            {
                if (SpecLoader.Verbs.Contains(verb))
                {
                    CheckOperation(expression, verb.ToLowerInvariant(), operationNode, parameters, document, findings);
                }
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

        findings.Add(new LintFinding.ParametersNotAnArray(where));
        return null;
    }

    /// <summary>
    /// Checks the reusable responses, request bodies and links a local <c>$ref</c> can inline. The
    /// loader resolves them at the use site, so a malformed media map here would drop the declared
    /// body with nothing left for the operation's own check to see.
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
                findings.Add(new LintFinding.ComponentResponsesNotAnObject());
            }
            else
            {
                foreach (var (name, node) in responses)
                {
                    var where = $"#/components/responses/{name}";
                    if (node is not JsonObject response)
                    {
                        findings.Add(new LintFinding.ComponentResponseNotAnObject(name));
                        continue;
                    }

                    var (target, nested) = RefTarget(document, response, where, "responses", findings);
                    if (target is not null && !nested)
                    {
                        CheckResponseObject(where, target, document, findings, status: null);
                    }
                }
            }
        }

        if (components.TryGetPropertyValue("requestBodies", out var bodiesNode) && bodiesNode is not null)
        {
            if (bodiesNode is not JsonObject bodies)
            {
                findings.Add(new LintFinding.ComponentRequestBodiesNotAnObject());
            }
            else
            {
                foreach (var (name, node) in bodies)
                {
                    var where = $"#/components/requestBodies/{name}";
                    if (node is not JsonObject body)
                    {
                        findings.Add(new LintFinding.ComponentRequestBodyNotAnObject(name));
                        continue;
                    }

                    CheckRequestBodyObject(where, body, findings);
                }
            }
        }

        if (components.TryGetPropertyValue("links", out var linksNode) && linksNode is not null)
        {
            if (linksNode is not JsonObject links)
            {
                findings.Add(new LintFinding.ComponentLinksNotAnObject());
            }
            else
            {
                foreach (var (name, node) in links)
                {
                    var where = $"#/components/links/{name}";
                    if (node is not JsonObject link)
                    {
                        findings.Add(new LintFinding.ComponentLinkNotAnObject(name));
                        continue;
                    }

                    var (target, nested) = RefTarget(document, link, where, "links", findings);
                    if (target is not null && !nested)
                    {
                        CheckLink(where, target, findings);
                    }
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
            findings.Add(new LintFinding.ResponsesNotAnObject(where));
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
                findings.Add(new LintFinding.ResponseNotAnObject(where, status));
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
                CheckResponseObject(site, target, document, findings, status);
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
            findings.Add(new LintFinding.RequestBodyNotAnObject(where));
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
                CheckOpaqueBody(where, component, document, findings);
                CheckSequenceBody(where, component, findings);
            }

            return;
        }

        var site = $"{where} requestBody";
        var (target, _) = RefTarget(document, body, site, "requestBodies", findings);
        if (target is not null)
        {
            CheckRequestBodyObject(site, target, findings);
            CheckMultipartBody(where, target, document, findings);
            CheckOpaqueBody(where, target, document, findings);
            CheckSequenceBody(where, target, findings);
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
            findings.Add(new LintFinding.ContentMissing(where));
            return;
        }

        CheckMediaMap(where, body, findings);
    }

    /// <summary>
    /// A body written in a media type the generator does not classify — <c>application/xml</c> — is
    /// sent as the caller's own text, so the schema behind it is not read at all: the element tree a
    /// structured schema describes is not something a string carries, and writing it would mean a
    /// syntax the emitter has no writer for. Such a body is refused rather than handed over as an
    /// untyped string, while a scalar schema keeps the text body it already is.
    /// </summary>
    private static void CheckOpaqueBody(
        string where,
        JsonObject body,
        JsonObject document,
        List<LintFinding> findings)
    {
        if (body["content"] is not JsonObject content ||
            SelectedMedia(content) is not { } selected ||
            selected.Media["schema"] is not JsonObject schema ||
            MediaTypes.KindOf(selected.MediaType) != BodyKind.Other ||
            !NamesAStructure(schema, document))
        {
            return;
        }

        findings.Add(new LintFinding.StructuredBodyNotWritten(where, selected.MediaType));
    }

    /// <summary>
    /// A media type that declares each entry in <c>itemSchema</c> rather than the whole value in
    /// <c>schema</c> describes a sequence, and the generator writes a sequence as the JSON array it
    /// serializes. Under any other syntax the entries have no writer, so the body is refused rather
    /// than handed over as one value.
    /// </summary>
    private static void CheckSequenceBody(
        string where,
        JsonObject body,
        List<LintFinding> findings)
    {
        if (body["content"] is not JsonObject content ||
            SelectedMedia(content) is not { } selected ||
            selected.Media["itemSchema"] is null ||
            MediaTypes.KindOf(selected.MediaType) == BodyKind.Json)
        {
            return;
        }

        findings.Add(new LintFinding.SequenceBodyNotWritten(where, selected.MediaType));
    }

    /// <summary>
    /// True when a schema describes a value of its own making rather than a single scalar: an object,
    /// an array, or a composition of one, read through a local component reference the way the loader
    /// reads it. That is the shape whose wire form the generator would have to write itself.
    /// </summary>
    private static bool NamesAStructure(JsonObject schema, JsonObject document)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var depth = 0; depth < 8; depth++)
        {
            if (schema["properties"] is JsonObject ||
                schema["items"] is not null ||
                schema["allOf"] is JsonArray ||
                NamesAnObjectOrArray(schema["type"]))
            {
                return true;
            }

            if (StringValue(schema["$ref"]) is not { } pointer ||
                !pointer.StartsWith("#/components/schemas/", StringComparison.Ordinal) ||
                !seen.Add(pointer) ||
                JsonPointers.Resolve(document, pointer) is not JsonObject next)
            {
                return false;
            }

            schema = next;
        }

        return false;
    }

    /// <summary>
    /// True for the <c>type</c> keyword of an object or an array, written as one name or, in 3.1, as
    /// the list a nullable type is written with.
    /// </summary>
    private static bool NamesAnObjectOrArray(JsonNode? type) => type switch
    {
        JsonValue value when value.TryGetValue<string>(out var name) => name is "object" or "array",
        JsonArray names => names.Any(static entry => StringValue(entry) is "object" or "array"),
        _ => false,
    };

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
    /// an encoding's style and <c>allowReserved</c> are not read. The headers an encoding declares
    /// travel on the part, so a header is only called out when it writes no value the part could
    /// send.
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
            findings.Add(new LintFinding.MultipartMediaTypeSubstituted(where, selected.MediaType));
        }

        if (selected.Media["schema"] is not JsonObject schema)
        {
            findings.Add(new LintFinding.MultipartSchemaMissing(where));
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
            findings.Add(new LintFinding.MultipartSchemaNamesNoParts(where));
            return;
        }

        if (properties.Count == 0)
        {
            findings.Add(new LintFinding.MultipartNoParts(where));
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
                findings.Add(new LintFinding.MultipartEntryCannotBeSplit(where, name));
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
                    findings.Add(new LintFinding.MultipartStyleNotRead(where, name, style));
                }

                if (entry["headers"] is JsonObject headers)
                {
                    findings.AddRange(UnvaluedHeaders(where, name, headers));
                }

                if (entry["allowReserved"] is JsonValue reserved &&
                    reserved.GetValueKind() == JsonValueKind.True)
                {
                    findings.Add(new LintFinding.MultipartAllowReservedNotRead(where, name));
                }

                if (StringValue(entry["contentType"]) is { } contentType &&
                    contentType.Contains('*', StringComparison.Ordinal))
                {
                    findings.Add(new LintFinding.MultipartContentTypeNotAMediaType(where, name, contentType));
                }
            }
        }
    }

    /// <summary>The headers a declared part sends no value for, one finding each.</summary>
    private static IEnumerable<LintFinding> UnvaluedHeaders(string where, string part, JsonObject headers) =>
        headers
            .Where(header => !StatesAValue(header.Value))
            .Select(header => (LintFinding)new LintFinding.MultipartHeaderNotValued(where, part, header.Key));

    /// <summary>
    /// True when a declared part header writes the value the part sends: its <c>example</c>, its
    /// schema's <c>default</c> or <c>const</c>, or the single entry of its <c>enum</c>. A header is
    /// typed rather than valued, so a header that writes none of those has nothing to send.
    /// </summary>
    private static bool StatesAValue(JsonNode? node) =>
        node is JsonObject header &&
        (WritesALiteral(header["example"]) ||
            (header["schema"] is JsonObject schema &&
                (WritesALiteral(schema["default"]) ||
                    WritesALiteral(schema["const"]) ||
                    (schema["enum"] is JsonArray values && values.Count == 1 && WritesALiteral(values[0])))));

    /// <summary>True when the node is a scalar a header can carry as its text.</summary>
    private static bool WritesALiteral(JsonNode? node) => node switch
    {
        JsonValue value when value.TryGetValue<string>(out _) => true,
        JsonValue value => value.GetValueKind() is JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number,
        _ => false,
    };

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
        MediaPreference? chosenRank = null;
        var chosenSchema = false;
        foreach (var (mediaType, node) in content)
        {
            if (node is not JsonObject media)
            {
                continue;
            }

            var rank = MediaTypes.Rank(mediaType);
            var hasSchema = media["schema"] is not null || media["itemSchema"] is not null;
            var better = chosen is null ||
                (hasSchema && !chosenSchema) ||
                (hasSchema == chosenSchema &&
                    (chosenRank is not { } taken ||
                        rank < taken ||
                        (rank == taken &&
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
        JsonObject document,
        List<LintFinding> findings,
        string? status)
    {
        if (response["description"] is null)
        {
            findings.Add(new LintFinding.ResponseDescriptionMissing(where));
        }

        CheckMediaMap(where, response, findings);

        // A header the selected response declares reaches its caller on the ApiResponse envelope,
        // so only a status the loader never selects - an error response, say - still loses its
        // headers. A component response has no status, so it says nothing either way.
        if (response.TryGetPropertyValue("headers", out var headers))
        {
            if (headers is not JsonObject headerMap)
            {
                findings.Add(new LintFinding.ResponseHeadersNotAnObject(where));
            }
            else if (headerMap.Count > 0 && status is not null && !ResponseStatus.IsSelectable(status))
            {
                findings.Add(new LintFinding.ResponseHeadersNotGenerated(where));
            }
        }

        if (response.TryGetPropertyValue("links", out var linksNode))
        {
            CheckResponseLinks(linksNode, new LinkCheck(where, document, findings));
        }
    }

    /// <summary>One response's link map and the read it is checked against.</summary>
    private sealed record LinkCheck(string Where, JsonObject Document, List<LintFinding> Findings);

    /// <summary>
    /// The links the selected response declares: each one is a follow-up call the emitter names, so
    /// the map and the links inside it are checked here. A link written as a reference to its own
    /// component is checked at the component, the way a component response is.
    /// </summary>
    private static void CheckResponseLinks(JsonNode? linksNode, LinkCheck check)
    {
        if (linksNode is not JsonObject links)
        {
            check.Findings.Add(new LintFinding.ResponseLinksNotAnObject(check.Where));
            return;
        }

        foreach (var (name, linkNode) in links)
        {
            var site = $"{check.Where} link {name}";
            if (linkNode is not JsonObject link)
            {
                check.Findings.Add(new LintFinding.ResponseLinkNotAnObject(site));
                continue;
            }

            if (NamesComponentEntry(link, "links"))
            {
                continue;
            }

            var (target, _) = RefTarget(check.Document, link, site, "links", check.Findings);
            if (target is not null)
            {
                CheckLink(site, target, check.Findings);
            }
        }
    }

    /// <summary>
    /// One link: the operation a response points a caller at. The specification requires
    /// <c>operationId</c> or <c>operationRef</c>, so a link naming neither points nowhere and the
    /// emitter writes no route for it; a <c>parameters</c> map that is not an object supplies nothing,
    /// so the arguments it writes would be lost without a word.
    /// </summary>
    private static void CheckLink(string where, JsonObject link, List<LintFinding> findings)
    {
        if (StringValue(link["operationId"]) is not { Length: > 0 } &&
            StringValue(link["operationRef"]) is not { Length: > 0 })
        {
            findings.Add(new LintFinding.ResponseLinkNamesNoOperation(where));
        }

        if (link.TryGetPropertyValue("parameters", out var parameters) && parameters is not JsonObject)
        {
            findings.Add(new LintFinding.LinkParametersNotAnObject(where));
        }
    }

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
                findings.Add(new LintFinding.RefNamesOtherKind(where, reference, folder, kind));
                return (null, false);
            }

            if (!followed.Add(reference))
            {
                findings.Add(new LintFinding.RefChainLoops(where, reference));
                return (null, false);
            }

            if (followed.Count > 8)
            {
                findings.Add(new LintFinding.RefChainTooLong(where));
                return (null, false);
            }

            if (JsonPointers.Resolve(document, reference) is not { } resolved)
            {
                return (null, false);
            }

            if (resolved is not JsonObject target)
            {
                findings.Add(new LintFinding.RefTargetNotAnObject(where, reference));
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
            findings.Add(new LintFinding.ContentNotAnObject(where));
            return;
        }

        foreach (var (mediaType, media) in content)
        {
            if (media is not JsonObject)
            {
                findings.Add(new LintFinding.MediaTypeNotAnObject(where, mediaType));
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
                findings.Add(new LintFinding.ParameterNotAnObject(where));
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
                    findings.Add(new LintFinding.SwaggerParameterIgnored(where, location, name));
                    break;
                case null:
                    findings.Add(new LintFinding.ParameterLocationMissing(where, name));
                    break;
                default:
                    findings.Add(new LintFinding.ParameterLocationUnsupported(where, name, location));
                    break;
            }

            if (location == "header" &&
                (name.Equals("Accept", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)))
            {
                findings.Add(new LintFinding.HeaderParameterSetByTransport(where, name));
            }

            if (parameter.ContainsKey("content") && parameter.ContainsKey("schema"))
            {
                findings.Add(new LintFinding.ParameterContentAndSchema(where, name));
            }

            // A wrong-typed flag is a shape error at its site, as nullable, readOnly and writeOnly
            // are; reading it as absent would send the value percent-encoded with nothing printed.
            if (parameter.TryGetPropertyValue("allowReserved", out var reserved) && !IsBoolean(reserved))
            {
                findings.Add(new LintFinding.ParameterAllowReservedNotBoolean(where, name));
            }

            if (parameter.TryGetPropertyValue("allowEmptyValue", out var emptyValue) && !IsBoolean(emptyValue))
            {
                findings.Add(new LintFinding.ParameterAllowEmptyValueNotBoolean(where, name));
            }

            if (location == "querystring" && !parameter.ContainsKey("content"))
            {
                findings.Add(new LintFinding.QueryStringParameterNeedsContent(where, name));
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
                findings.Add(new LintFinding.PathParameterNotRequired(where, name));
            }

            if (location == "path" && AllowsNull(parameter["schema"], document))
            {
                findings.Add(new LintFinding.PathParameterAllowsNull(where, name));
            }

            // A query parameter is the only place the name[key] form is sent, so a query
            // deepObject is serialized rather than dropped; elsewhere the style cannot apply.
            if (StringValue(parameter["style"]) == "deepObject" &&
                location is not null and not "query")
            {
                findings.Add(new LintFinding.DeepObjectNotSerialized(where, name, location));
            }

            if (location is "header" or "cookie" or "path" or "querystring" &&
                parameter["allowReserved"] is JsonValue allowsReserved &&
                allowsReserved.TryGetValue<bool>(out var keepReserved) &&
                keepReserved)
            {
                findings.Add(new LintFinding.AllowReservedIgnored(where, location, name));
            }

            // An empty pair is a query shape: a header, a cookie, a path segment and the
            // querystring object all carry a value of their own, so the flag cannot apply there.
            if (location is "header" or "cookie" or "path" or "querystring" &&
                parameter["allowEmptyValue"] is JsonValue allowsEmpty &&
                allowsEmpty.TryGetValue<bool>(out var sendsEmpty) &&
                sendsEmpty)
            {
                findings.Add(new LintFinding.AllowEmptyValueIgnored(where, location, name));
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
                findings.Add(new LintFinding.ParameterContentNotAnObject(where, name));
            }
            else
            {
                findings.Add(new LintFinding.ParameterWithoutSchemaOrContent(where, name));
            }

            return;
        }

        var typed = false;
        foreach (var (mediaType, media) in map)
        {
            if (MediaTarget(document, media) is not { } entry)
            {
                findings.Add(new LintFinding.ParameterMediaTypeNotAnObject(where, name, mediaType));
                continue;
            }

            typed |= entry.ContainsKey("schema");
        }

        if (!typed)
        {
            findings.Add(new LintFinding.ParameterContentWithoutSchema(where, name));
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
            findings.Add(new LintFinding.PathParameterMatchesNoPlaceholder(where, name, near));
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
            findings.Add(new LintFinding.QueryAndQueryStringCombined(where));
        }

        if (queryStrings > 1)
        {
            findings.Add(new LintFinding.QueryStringRepeated(where));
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
                findings.Add(new LintFinding.DuplicateParameter(where, location, name));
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
                        (PayloadKeys.Contains(key) || IsExtension(key)))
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
            findings.Add(new LintFinding.RefNotAString(where));
            return;
        }

        if (!reported.Add(reference))
        {
            return;
        }

        // A reference that writes a URI may still be answered inside this document: an $id a
        // subschema declares makes it a local name, not a remote target.
        if (JsonPointers.Resolve(root, reference) is null)
        {
            findings.Add(JsonPointers.IsLocal(reference)
                ? new LintFinding.RefDoesNotResolve(where, reference)
                : new LintFinding.ExternalRefNotResolved(where, reference));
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
                    // the subtypes of one discriminated base: it is typed as that base. Neither is
                    // carried as raw JSON.
                    var unionHasNoModel = !modelBases.Contains(where) &&
                        !UnionNamesADiscriminatedBase(item, document);
                    if (unionHasNoModel && item.ContainsKey("oneOf"))
                    {
                        unions.Add("oneOf", ShapeOf(item["oneOf"]), shapeInSingle: false, where);
                    }

                    if (unionHasNoModel && item.ContainsKey("anyOf"))
                    {
                        unions.Add("anyOf", ShapeOf(item["anyOf"]), shapeInSingle: false, where);
                    }

                    if (unionHasNoModel && item["type"] is JsonArray types)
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
                        (PayloadKeys.Contains(key) || IsExtension(key)))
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
                findings.Add(new LintFinding.UnionHasNoModel(
                    site.Places[0],
                    site.Kind,
                    site.Shape,
                    site.ShapeInSingle,
                    site.Places.Count));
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
        if (!document.TryGetPropertyValue("servers", out var node) || node is null)
        {
            findings.Add(new LintFinding.ServerBaseUrlMissing(baseUrl));
            return;
        }

        if (node is not JsonArray servers)
        {
            findings.Add(new LintFinding.DocumentServersNotAnArray());
            return;
        }

        if (servers.Count == 0)
        {
            findings.Add(new LintFinding.ServerBaseUrlMissing(baseUrl));
            return;
        }

        if (servers[0] is not JsonObject server)
        {
            findings.Add(new LintFinding.ServerEntryNotAnObject());
            return;
        }

        if (StringValue(server["url"]) is not { Length: > 0 } declared)
        {
            findings.Add(new LintFinding.ServerBaseUrlMissing(baseUrl));
            return;
        }

        // OpenAPI requires a string default for every server variable, and the loader replaces
        // nothing else, so a hole in an otherwise absolute URL would reach the caller.
        if (UnfilledDefault(declared, server) is { } defect)
        {
            findings.Add(defect);
            return;
        }

        var substituted = SpecLoader.SubstituteServerVariables(
            declared,
            JsonSerializer.SerializeToElement(server));

        // Only a default that itself spells another {variable} gets this far.
        if (substituted.IndexOf('{') >= 0 || substituted.IndexOf('}') >= 0)
        {
            findings.Add(new LintFinding.ServerUrlStillTemplated());
            return;
        }

        if (SpecLoader.IsHttpUrl(substituted) ||
            ResolvesAgainstSelf(document, substituted))
        {
            // A base URL is combined with an operation path, so a query or fragment cannot survive:
            // the loader keeps the host and path and says so rather than dropping the rest silently.
            if (DroppedServerUrlTail(substituted) is { } tail)
            {
                findings.Add(new LintFinding.ServerUrlTailDropped(tail));
            }

            return;
        }

        findings.Add(
            Uri.TryCreate(substituted, UriKind.Absolute, out _)
                ? new LintFinding.ServerUrlNotHttp(baseUrl)
                : new LintFinding.ServerUrlRelative(baseUrl));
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
    private static LintFinding? UnfilledDefault(string url, JsonObject server)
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
                return new LintFinding.ServerVariableDefaultMissing(name);
            }

            if (StringValue(value) is null)
            {
                return new LintFinding.ServerVariableDefaultNotAString(name);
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

    /// <summary>
    /// The document's root <c>webhooks</c> map. Each entry is a path item the server sends to, so
    /// its operations are read like a path's — their parameters, body and responses — since the
    /// payload a receiver reads is typed from them. A webhook written as a <c>$ref</c> is checked
    /// where the component is written, so the same path item is not reported once per name that
    /// reaches it.
    /// </summary>
    private static void CheckWebhooks(JsonObject document, List<LintFinding> findings)
    {
        if (document["webhooks"] is not { } webhooks)
        {
            return;
        }

        if (webhooks is not JsonObject map)
        {
            findings.Add(new LintFinding.WebhooksNotAnObject());
            return;
        }

        foreach (var (name, node) in map)
        {
            if (IsExtension(name))
            {
                continue;
            }

            if (node is not JsonObject pathItem)
            {
                findings.Add(new LintFinding.WebhookNotAnObject(name));
                continue;
            }

            if (pathItem.ContainsKey("$ref"))
            {
                continue;
            }

            var resolved = ResolvePathItem(pathItem, document);
            var parameters = CheckParameters(name, Parameters(resolved, name, findings), document, findings);
            foreach (var (verb, operationNode) in resolved)
            {
                if (SpecLoader.Verbs.Contains(verb))
                {
                    CheckOperation(name, verb.ToLowerInvariant(), operationNode, parameters, document, findings);
                }
            }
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
                    findings.Add(new LintFinding.NullableRewritten(where, type));
                }

                foreach (var (key, value) in item.ToList())
                {
                    // An extension and a payload are data; a webhook's operations are read
                    // like a path's, so a nullable in one is repaired with it.
                    if (!schemaNames &&
                        (PayloadKeys.Contains(key) || IsExtension(key)))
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