using System.Text.Json;
using System.Text.Json.Nodes;

namespace YouTrack.DotNet.Generator;

internal enum LintSeverity
{
    Error,
    Warning,
    Fixed,
}

internal sealed record LintFinding(LintSeverity Severity, string Message);

/// <summary>What one lint run found, and what it repaired when fixes were allowed.</summary>
internal sealed class LintReport
{
    public List<LintFinding> Findings { get; } = [];

    public int ErrorCount => Findings.Count(static finding => finding.Severity == LintSeverity.Error);

    public int WarningCount => Findings.Count(static finding => finding.Severity == LintSeverity.Warning);

    public int FixedCount => Findings.Count(static finding => finding.Severity == LintSeverity.Fixed);

    public void Error(string message) => Findings.Add(new LintFinding(LintSeverity.Error, message));

    public void Warning(string message) => Findings.Add(new LintFinding(LintSeverity.Warning, message));

    public void Fixed(string message) => Findings.Add(new LintFinding(LintSeverity.Fixed, message));

    /// <summary>Prints nothing for a clean document, so the usual run stays quiet.</summary>
    public void Write(TextWriter output)
    {
        if (Findings.Count == 0)
        {
            return;
        }

        output.WriteLine($"lint:       {ErrorCount} error(s), {WarningCount} warning(s), {FixedCount} fixed");
        foreach (var finding in Findings)
        {
            output.WriteLine($"{Label(finding.Severity)} {finding.Message}");
        }
    }

    private static string Label(LintSeverity severity) => severity switch
    {
        LintSeverity.Error => "error:     ",
        LintSeverity.Warning => "warning:   ",
        _ => "fixed:     ",
    };
}

/// <summary>
/// Checks a document before it becomes code and repairs the shapes that can be repaired without
/// guessing: 3.1 documents that still spell nullability as 3.0's <c>nullable</c>. Anything that
/// needs another file — a dangling or external <c>$ref</c>, a Swagger 2.0 document — is reported
/// instead of rewritten.
/// </summary>
internal static class SpecLint
{
    public static LintReport Analyze(JsonObject document, bool fix = false)
    {
        var report = new LintReport();

        CheckVersion(document, report);
        CheckInfo(document, report);
        CheckSchemas(document, report);
        CheckPaths(document, report);
        CheckRefs(document, "$", document, report, new HashSet<string>(StringComparer.Ordinal));
        CheckUnsupported(document, "$", report);
        CheckServers(document, report);

        if (fix)
        {
            ConvertNullable(document, report);
        }

        return report;
    }

    private static void CheckVersion(JsonObject document, LintReport report)
    {
        if (StringValue(document["openapi"]) is not { Length: > 0 } version)
        {
            report.Error(StringValue(document["swagger"]) is { Length: > 0 } swagger
                ? $"Swagger {swagger} documents are not supported; expected OpenAPI 3.0.x or 3.1.x"
                : "missing 'openapi' version; expected OpenAPI 3.0.x or 3.1.x");
            return;
        }

        if (!version.StartsWith("3.", StringComparison.Ordinal))
        {
            report.Error($"unsupported OpenAPI version '{version}'; expected 3.0.x or 3.1.x");
        }
    }

    private static void CheckInfo(JsonObject document, LintReport report)
    {
        if (document["info"] is not JsonObject info)
        {
            report.Warning("no info block; refresh cannot name the spec file");
            return;
        }

        if (StringValue(info["title"]) is not { Length: > 0 })
        {
            report.Warning("info.title is missing");
        }

        if (StringValue(info["version"]) is not { Length: > 0 })
        {
            report.Warning("info.version is missing");
        }
    }

    private static void CheckSchemas(JsonObject document, LintReport report)
    {
        if (!document.TryGetPropertyValue("components", out var componentsNode) || componentsNode is null)
        {
            report.Warning("no components.schemas; no models to generate");
            return;
        }

        if (componentsNode is not JsonObject components)
        {
            report.Error("components is not an object");
            return;
        }

        if (!components.TryGetPropertyValue("schemas", out var schemasNode) || schemasNode is null)
        {
            report.Warning("no components.schemas; no models to generate");
            return;
        }

        if (schemasNode is not JsonObject schemas)
        {
            report.Error("components.schemas is not an object");
            return;
        }

        var types = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (name, _) in schemas)
        {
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
                report.Error($"schemas {string.Join(", ", owners)} all map to the C# type '{type}'");
            }
        }
    }

    private static void CheckPaths(JsonObject document, LintReport report)
    {
        if (!document.TryGetPropertyValue("paths", out var pathsNode) || pathsNode is null)
        {
            report.Warning("no paths block; no operations to generate");
            return;
        }

        if (pathsNode is not JsonObject paths)
        {
            report.Error("paths is not an object");
            return;
        }

        foreach (var (path, node) in paths)
        {
            if (node is not JsonObject item)
            {
                report.Error($"{path}: path item is not an object");
                continue;
            }

            CheckParameters(path, item["parameters"] as JsonArray, report);
            foreach (var (verb, operationNode) in item)
            {
                if (!SpecLoader.Verbs.Contains(verb))
                {
                    continue;
                }

                if (operationNode is not JsonObject operation)
                {
                    report.Error($"{verb.ToUpperInvariant()} {path}: operation is not an object");
                    continue;
                }

                CheckParameters($"{verb.ToUpperInvariant()} {path}", operation["parameters"] as JsonArray, report);
            }
        }
    }

    private static void CheckParameters(string where, JsonArray? parameters, LintReport report)
    {
        if (parameters is null)
        {
            return;
        }

        foreach (var node in parameters)
        {
            if (node is not JsonObject parameter || parameter.ContainsKey("$ref"))
            {
                continue;
            }

            var name = StringValue(parameter["name"]) ?? "<unnamed>";
            switch (StringValue(parameter["in"]))
            {
                case "header" or "cookie":
                    report.Warning($"{where}: {StringValue(parameter["in"])} parameter '{name}' is ignored");
                    break;
                case "body" or "formData":
                    report.Warning($"{where}: Swagger 2.0 '{StringValue(parameter["in"])}' parameter '{name}' is ignored");
                    break;
                case null:
                    report.Error($"{where}: parameter '{name}' has no 'in'");
                    break;
            }
        }
    }

    private static void CheckRefs(
        JsonObject root,
        string where,
        JsonNode? node,
        LintReport report,
        HashSet<string> reported)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var (key, value) in item.ToList())
                {
                    if (key is "example" or "examples" or "default" or "enum" or "const")
                    {
                        continue;
                    }

                    if (key == "$ref")
                    {
                        CheckRef(root, where, value, report, reported);
                        continue;
                    }

                    CheckRefs(root, $"{where}/{key}", value, report, reported);
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    CheckRefs(root, $"{where}[{index}]", array[index], report, reported);
                }

                break;
        }
    }

    private static void CheckRef(
        JsonObject root,
        string where,
        JsonNode? node,
        LintReport report,
        HashSet<string> reported)
    {
        if (node is not JsonValue value || !value.TryGetValue<string>(out var reference))
        {
            report.Error($"{where}: $ref is not a string");
            return;
        }

        if (!reported.Add(reference))
        {
            return;
        }

        if (!JsonPointers.IsLocal(reference))
        {
            report.Warning($"{where}: external $ref '{reference}' is not resolved");
        }
        else if (JsonPointers.Resolve(root, reference) is null)
        {
            report.Error($"{where}: $ref '{reference}' does not resolve");
        }
    }

    private static void CheckUnsupported(JsonNode? node, string where, LintReport report)
    {
        switch (node)
        {
            case JsonObject item:
                if (item.ContainsKey("oneOf"))
                {
                    report.Warning($"{where}: oneOf maps to JsonElement");
                }

                if (item.ContainsKey("anyOf"))
                {
                    report.Warning($"{where}: anyOf maps to JsonElement");
                }

                if (item["type"] is JsonArray types)
                {
                    var names = types
                        .Select(static type => type is JsonValue value && value.TryGetValue<string>(out var name)
                            ? name
                            : null)
                        .Where(static name => name is not null and not "null")
                        .ToList();
                    if (names.Count > 1)
                    {
                        report.Warning($"{where}: type union [{string.Join(", ", names)}] maps to JsonElement");
                    }
                }

                foreach (var (key, value) in item)
                {
                    if (key is "example" or "examples" or "default" or "enum" or "const")
                    {
                        continue;
                    }

                    CheckUnsupported(value, $"{where}/{key}", report);
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    CheckUnsupported(array[index], $"{where}[{index}]", report);
                }

                break;
        }
    }

    private static void CheckServers(JsonObject document, LintReport report)
    {
        if (document["servers"] is JsonArray { Count: > 0 } servers &&
            servers[0] is JsonObject server &&
            StringValue(server["url"]) is { Length: > 0 } url &&
            Uri.TryCreate(url, UriKind.Absolute, out _))
        {
            return;
        }

        report.Warning("no absolute servers[0].url; the base URL falls back to https://youtrack.example.com/api/");
    }

    /// <summary>
    /// JSON Schema 2020-12 dropped <c>nullable</c>, so a 3.1 document still carrying it describes
    /// the opposite of what its author meant. Where the sibling <c>type</c> is a plain string the
    /// two spellings can be exchanged without guessing.
    /// </summary>
    private static void ConvertNullable(JsonObject document, LintReport report)
    {
        if (StringValue(document["openapi"]) is not { } version ||
            !version.StartsWith("3.1", StringComparison.Ordinal) ||
            document["components"] is not JsonObject components ||
            components["schemas"] is not JsonObject schemas)
        {
            return;
        }

        foreach (var (name, schema) in schemas)
        {
            ConvertNullable(schema, $"#/components/schemas/{name}", report);
        }
    }

    private static void ConvertNullable(JsonNode? node, string where, LintReport report)
    {
        switch (node)
        {
            case JsonObject item:
                if (item["nullable"] is JsonValue flag &&
                    flag.TryGetValue<bool>(out var nullable) &&
                    nullable &&
                    item["type"] is JsonValue typeValue &&
                    typeValue.TryGetValue<string>(out var type) &&
                    type is not "null")
                {
                    item.Remove("nullable");
                    item["type"] = new JsonArray(JsonValue.Create(type), JsonValue.Create("null"));
                    report.Fixed($"{where}: nullable rewritten as type [{type}, null]");
                    return;
                }

                foreach (var (key, value) in item.ToList())
                {
                    if (key is "example" or "examples" or "default" or "enum" or "const")
                    {
                        continue;
                    }

                    ConvertNullable(value, $"{where}/{key}", report);
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    ConvertNullable(array[index], $"{where}[{index}]", report);
                }

                break;
        }
    }

    private static string? StringValue(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}