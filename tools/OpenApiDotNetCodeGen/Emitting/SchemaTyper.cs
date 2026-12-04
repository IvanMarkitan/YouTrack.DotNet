using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal readonly record struct CsType(
    string Name,
    bool IsReference,
    bool AlwaysNullable,
    bool IsMap = false);

/// <summary>
/// The C# type a schema position is written as. The loader keeps a schema as the JSON the
/// document spelled, so the type of a property, a body or a response is decided here from that
/// shape and the models around it: a reference names a model (or the shape a scalar root holds),
/// an array nests its item, and a map nests the type of its <c>additionalProperties</c>.
/// </summary>
internal sealed class SchemaTyper
{
    private readonly Spec _spec;

    public SchemaTyper(Spec spec) => _spec = spec;

    /// <summary>
    /// Types <paramref name="schema"/>. <paramref name="modelName"/> rewrites every model name
    /// the value carries, which an operation signature uses to prefix the contract namespace while
    /// a property leaves the name to the file's imports. <paramref name="inline"/> is the model the
    /// loader registered for an object written at this position — or, for an array, for its
    /// elements — so the value is a class rather than raw JSON.
    /// </summary>
    public CsType Map(
        JsonElement schema,
        Func<string, string>? modelName = null,
        HashSet<string>? resolving = null,
        string? inline = null)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
        }

        if (inline is not null)
        {
            var inlineName = Model(inline, modelName);
            if (SchemaTypes.Name(schema) != "array")
            {
                return new CsType(inlineName, IsReference: true, AlwaysNullable: false);
            }

            // An element the document lets be null keeps the `?` the same position carries when
            // it is a scalar or a reference.
            var nullable = schema.TryGetProperty("items", out var element) &&
                SchemaTypes.Nullable(element);
            return new CsType(
                $"List<{inlineName}{(nullable ? "?" : string.Empty)}>",
                IsReference: true,
                AlwaysNullable: false);
        }

        if (schema.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String &&
            reference.GetString() is { } target)
        {
            // A scalar root writes no class, so the reference is typed from the shape it names.
            if (_spec.SchemaOf(target) is { IsScalarRoot: true } scalar)
            {
                resolving ??= new HashSet<string>(StringComparer.Ordinal);
                if (resolving.Add(scalar.Name))
                {
                    try
                    {
                        return Map(scalar.Shape, modelName, resolving);
                    }
                    finally
                    {
                        resolving.Remove(scalar.Name);
                    }
                }

                return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
            }

            return _spec.TypeNameOf(target) is { } referenced
                ? new CsType(Model(referenced, modelName), IsReference: true, AlwaysNullable: false)
                : new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (part.ValueKind == JsonValueKind.Object &&
                    part.TryGetProperty("$ref", out var composed) &&
                    composed.ValueKind == JsonValueKind.String &&
                    _spec.TypeNameOf(composed.GetString()!) is { } composedType)
                {
                    return new CsType(Model(composedType, modelName), IsReference: true, AlwaysNullable: false);
                }
            }

            return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
        }

        // A union of a discriminated hierarchy's subtypes is carried by that base: the generated
        // converter reads the discriminator and builds the subtype, so the value is not raw JSON.
        if (SchemaTypes.IsUnion(schema) && _spec.UnionTypeName(schema) is { } union)
        {
            return new CsType(Model(union, modelName), IsReference: true, AlwaysNullable: false);
        }

        var type = SchemaTypes.Name(schema);
        switch (type)
        {
            case "array":
                var item = schema.TryGetProperty("items", out var items)
                    ? Map(items, modelName, resolving)
                    : new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
                var itemName = item.AlwaysNullable ? item.Name + "?" : item.Name;
                return new CsType($"List<{itemName}>", IsReference: true, AlwaysNullable: false);
            case "object":
                // `additionalProperties` names the members of a map; a bare `true` has no value
                // schema, so nothing is left to type them with.
                if (schema.TryGetProperty("additionalProperties", out var additional) &&
                    additional.ValueKind == JsonValueKind.Object)
                {
                    var mapped = Map(additional, modelName, resolving);
                    var mappedName = mapped.AlwaysNullable ? mapped.Name + "?" : mapped.Name;
                    return new CsType(
                        $"Dictionary<string, {mappedName}>",
                        IsReference: true,
                        AlwaysNullable: false,
                        IsMap: true);
                }

                // A free-form object — no fixed member, and no schema saying what its keys hold —
                // is a JSON object whose keys the document never names.
                if (HasProperties(schema) ||
                    (schema.TryGetProperty("additionalProperties", out var closed) &&
                        closed.ValueKind == JsonValueKind.False))
                {
                    return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
                }

                return new CsType(
                    "Dictionary<string, JsonElement>",
                    IsReference: true,
                    AlwaysNullable: false,
                    IsMap: true);
            case "string":
                return new CsType("string", IsReference: true, AlwaysNullable: false);
            case "boolean":
                return new CsType("bool", IsReference: false, AlwaysNullable: false);
            case "integer":
                var format = schema.TryGetProperty("format", out var formatProperty) ? formatProperty.GetString() : null;
                return new CsType(format == "int64" ? "long" : "int", IsReference: false, AlwaysNullable: false);
            case "number":
                return new CsType("double", IsReference: false, AlwaysNullable: false);
            default:
                return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
        }
    }

    /// <summary>
    /// The schema a local reference names, following a chain of references, or the schema itself
    /// when it names none. A <c>$ref</c> that resolves nowhere keeps the reference, so a caller
    /// sees the position as unreadable rather than as an empty schema.
    /// </summary>
    public JsonElement Dereference(JsonElement schema)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (schema.ValueKind == JsonValueKind.Object &&
            SchemaTypes.Reference(schema) is { } reference &&
            seen.Add(reference) &&
            _spec.SchemaOf(reference) is { } target)
        {
            schema = target.Shape;
        }

        return schema;
    }

    /// <summary>
    /// The <c>Dictionary</c> type a map root is written as — a schema carrying
    /// <c>additionalProperties</c> and no model of its own, or a reference to such a component.
    /// <see langword="null"/> for every other position, including a bare
    /// <c>additionalProperties: true</c>, whose values have no shape to name.
    /// </summary>
    public string? Dictionary(JsonElement schema, Func<string, string>? modelName = null)
    {
        var mapped = Map(schema, modelName);
        return mapped.IsMap ? mapped.Name : null;
    }

    /// <summary>True when the schema names a fixed member list, directly or through an allOf part.</summary>
    private static bool HasProperties(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (schema.TryGetProperty("properties", out var properties) &&
            properties.ValueKind == JsonValueKind.Object &&
            properties.EnumerateObject().Any())
        {
            return true;
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (HasProperties(part))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string Model(string name, Func<string, string>? modelName) =>
        modelName is null ? name : modelName(name);
}