using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal readonly record struct CsType(string Name, bool IsReference, bool AlwaysNullable);

internal sealed class ModelEmitter
{
    private readonly Spec _spec;
    private readonly string _directory;
    private readonly List<string>? _warnings;
    private readonly CodeGenSettings _settings;
    private readonly Dictionary<string, string> _discriminatorValues = new(StringComparer.Ordinal);

    public ModelEmitter(
        Spec spec,
        string directory,
        List<string>? warnings = null,
        CodeGenSettings? settings = null)
    {
        _spec = spec;
        _directory = directory;
        _warnings = warnings;
        _settings = settings ?? CodeGenSettings.Default;

        foreach (var schema in spec.Schemas)
        {
            foreach (var (value, target) in schema.DiscriminatorMapping)
            {
                if (spec.ByName.ContainsKey(target) && !_discriminatorValues.ContainsKey(target))
                {
                    _discriminatorValues[target] = value;
                }
            }
        }
    }

    public void Emit()
    {
        foreach (var schema in _spec.Schemas)
        {
            if (!schema.MapsToJsonElement && !schema.IsScalarRoot)
            {
                Write(schema);
            }
        }
    }

    private void Write(SchemaInfo schema)
    {
        var writer = new CodeWriter();
        writer.Line(string.IsNullOrWhiteSpace(schema.Description)
            ? $"/// <summary>Model for the <c>{Naming.Xml(schema.Name)}</c> schema.</summary>"
            : $"/// <summary>{Naming.Summary(schema.Description)}</summary>");

        var discriminator = EffectiveDiscriminator(schema);
        var polymorphic = discriminator is not null && schema.Children.Count > 0;
        WarnAboutFurtherDiscriminatorBases(schema);
        if (polymorphic)
        {
            var entries = new List<string> { $"\"{Naming.Literal(discriminator!)}\"" };
            foreach (var (type, value) in DerivedTypes(schema, discriminator!))
            {
                entries.Add($"\"{Naming.Literal(value)}\"");
                entries.Add($"typeof({type})");
            }

            writer.Line($"[{_settings.DiscriminatorAttributeName}({string.Join(", ", entries)})]");
        }

        if (schema.Deprecated)
        {
            writer.Line(Deprecation.Attribute);
        }

        var name = TypeName(schema.Name);
        var baseName = schema.BaseReference is null ? null : _spec.TypeNameOf(schema.BaseReference);
        writer.Open(baseName is null ? $"public partial class {name}" : $"public partial class {name} : {baseName}");
        WriteProperties(writer, schema, name, polymorphic);
        writer.Close();
        var domain = _settings.ModelDomain(name);
        if (_settings.ModelDomainMissed?.Invoke(name) == true)
        {
            _warnings?.Add($"no model domain for {schema.Name}; writing it to {domain}.");
        }

        GeneratedFile.Write(
            writer,
            Path.Combine(_directory, domain, _settings.FileName(name)),
            _settings.ContractsNamespace,
            NamesObsoleteModel(schema, polymorphic));
    }

    /// <summary>
    /// True when the file names a type the document deprecates: its own class, a base it derives
    /// from, a descendant its discriminator attribute names, or a property typed with one.
    /// </summary>
    private bool NamesObsoleteModel(SchemaInfo schema, bool polymorphic) =>
        schema.Deprecated ||
        (schema.BaseReference is { } baseReference && _spec.SchemaOf(baseReference)?.Deprecated == true) ||
        (polymorphic && Descendants(schema).Any(descendant =>
            _spec.ByName.GetValueOrDefault(descendant)?.Deprecated == true)) ||
        schema.Properties.Any(property => Deprecation.NamesDeprecatedModel(_spec, property.Schema));

    private void WriteProperties(CodeWriter writer, SchemaInfo schema, string className, bool polymorphic)
    {
        var inherited = InheritedPropertyNames(schema);
        var used = new HashSet<string>(inherited, StringComparer.Ordinal);

        foreach (var property in schema.Properties)
        {
            if (polymorphic && property.JsonName == "$type")
            {
                continue;
            }

            if (inherited.Contains(property.JsonName))
            {
                continue;
            }

            var name = Naming.Property(property.JsonName);
            if (name == className)
            {
                name += "_";
            }

            while (!used.Add(name))
            {
                name += "_";
            }

            var type = MapType(property.Schema);
            var optional = !property.Required || property.Nullable || type.AlwaysNullable;
            var typeName = optional ? type.Name + "?" : type.Name;
            var initializer = !optional && type.IsReference ? " = default!;" : string.Empty;

            writer.Line(string.IsNullOrWhiteSpace(property.Description)
                ? $"/// <summary>The <c>{Naming.Xml(property.JsonName)}</c> field.</summary>"
                : $"/// <summary>{Naming.Summary(property.Description)}</summary>");

            // A $ref carries nothing of its own, so the value it names keeps its own read-only
            // flag and allowed values: the component root is where a document usually says them.
            var referenced = ReferencedSchema(property.Schema);

            var remarks = new List<string>();
            if (property.ReadOnly || IsReadOnly(referenced))
            {
                remarks.Add("Read-only.");
            }

            var allowed = AllowedValues(property.Schema) ??
                (referenced is null ? null : AllowedValues(referenced.Shape));
            if (allowed is not null)
            {
                remarks.Add(allowed);
            }

            if (remarks.Count > 0)
            {
                writer.Line($"/// <remarks>{Naming.Xml(string.Join(' ', remarks))}</remarks>");
            }

            if (property.Deprecated || referenced?.Deprecated == true)
            {
                writer.Line(Deprecation.Attribute);
            }

            writer.Line($"[JsonPropertyName(\"{Naming.Literal(property.JsonName)}\")]");
            writer.Line($"public {typeName} {name} {{ get; set; }}{initializer}");
            writer.Line();
        }
    }

    private HashSet<string> InheritedPropertyNames(SchemaInfo schema)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var current = schema.BaseName;
        while (current is not null && _spec.ByName.TryGetValue(current, out var parent))
        {
            foreach (var property in parent.Properties)
            {
                names.Add(property.JsonName);
            }

            current = parent.BaseName;
        }

        return names;
    }

    /// <summary>
    /// Reports a discriminator base that arrives only as a further <c>allOf</c> base. A C# class has
    /// one base, so the subtype cannot join that hierarchy and would silently stay outside it.
    /// </summary>
    private void WarnAboutFurtherDiscriminatorBases(SchemaInfo schema)
    {
        if (_warnings is null || schema.ExtraBaseReferences.Count == 0)
        {
            return;
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in schema.ExtraBaseReferences)
        {
            if (_spec.SchemaOf(reference) is { } source)
            {
                WarnAboutFurtherBase(schema, source, visited, reported);
            }
        }
    }

    private void WarnAboutFurtherBase(
        SchemaInfo owner,
        SchemaInfo source,
        HashSet<string> visited,
        HashSet<string> reported)
    {
        if (!visited.Add(source.Name))
        {
            return;
        }

        if (source.DiscriminatorProperty is not null &&
            !DerivesFrom(owner, source.Name) &&
            reported.Add(source.Name))
        {
            _warnings?.Add(
                $"{owner.Name}: further allOf base {source.Name} carries a discriminator, but a C# " +
                $"class has one base; {source.Name} gets no subtype for {owner.Name}.");
        }

        if (source.BaseReference is not null && _spec.SchemaOf(source.BaseReference) is { } parent)
        {
            WarnAboutFurtherBase(owner, parent, visited, reported);
        }

        foreach (var inherited in source.ExtraBaseReferences)
        {
            if (_spec.SchemaOf(inherited) is { } further)
            {
                WarnAboutFurtherBase(owner, further, visited, reported);
            }
        }
    }

    /// <summary>True when <paramref name="name"/> is one of the C# bases of <paramref name="schema"/>.</summary>
    private bool DerivesFrom(SchemaInfo schema, string name)
    {
        var current = schema.BaseName;
        while (current is not null && _spec.ByName.TryGetValue(current, out var parent))
        {
            if (string.Equals(parent.Name, name, StringComparison.Ordinal))
            {
                return true;
            }

            current = parent.BaseName;
        }

        return false;
    }

    private string? EffectiveDiscriminator(SchemaInfo schema)
    {
        var current = schema;
        while (current is not null)
        {
            if (current.DiscriminatorProperty is not null)
            {
                return current.DiscriminatorProperty;
            }

            current = current.BaseName is not null && _spec.ByName.TryGetValue(current.BaseName, out var parent)
                ? parent
                : null;
        }

        return null;
    }

    private IEnumerable<(string Type, string Value)> DerivedTypes(SchemaInfo root, string discriminator)
    {
        var used = new HashSet<string>(StringComparer.Ordinal) { discriminator };
        foreach (var descendant in Descendants(root))
        {
            var type = TypeName(descendant);
            var value = _discriminatorValues.GetValueOrDefault(descendant, descendant);
            if (!used.Add(value))
            {
                var assigned = descendant;
                for (var suffix = 2; !used.Add(assigned); suffix++)
                {
                    assigned = $"{descendant}_{suffix}";
                }

                _warnings?.Add(
                    $"duplicate discriminator value '{value}' under {root.Name}; using '{assigned}' instead.");
                value = assigned;
            }

            yield return (type, value);
        }
    }

    private List<string> Descendants(SchemaInfo root)
    {
        var result = new List<string>();
        var queue = new Queue<string>(root.Children.OrderBy(static name => name, StringComparer.Ordinal));
        while (queue.Count > 0)
        {
            var name = queue.Dequeue();
            if (result.Contains(name))
            {
                continue;
            }

            result.Add(name);
            if (_spec.ByName.TryGetValue(name, out var schema))
            {
                foreach (var child in schema.Children.OrderBy(static child => child, StringComparer.Ordinal))
                {
                    queue.Enqueue(child);
                }
            }
        }

        return result;
    }

    private CsType MapType(JsonElement schema, HashSet<string>? resolving = null)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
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
                        return MapType(scalar.Shape, resolving);
                    }
                    finally
                    {
                        resolving.Remove(scalar.Name);
                    }
                }

                return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
            }

            return _spec.TypeNameOf(target) is { } referenced
                ? new CsType(referenced, IsReference: true, AlwaysNullable: false)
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
                    return new CsType(composedType, IsReference: true, AlwaysNullable: false);
                }
            }

            return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
        }

        // A union of a discriminated hierarchy's subtypes is carried by that base: the generated
        // converter reads the discriminator and builds the subtype, so the value is not raw JSON.
        if (SchemaTypes.IsUnion(schema) && _spec.UnionTypeName(schema) is { } union)
        {
            return new CsType(union, IsReference: true, AlwaysNullable: false);
        }

        var type = SchemaTypes.Name(schema);
        switch (type)
        {
            case "array":
                var item = schema.TryGetProperty("items", out var items)
                    ? MapType(items, resolving)
                    : new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
                var itemName = item.AlwaysNullable ? item.Name + "?" : item.Name;
                return new CsType($"List<{itemName}>", IsReference: true, AlwaysNullable: false);
            case "object":
                // `additionalProperties` names the members of a map; a bare `true` has no value
                // schema, so nothing is left to type them with.
                if (schema.TryGetProperty("additionalProperties", out var additional) &&
                    additional.ValueKind == JsonValueKind.Object)
                {
                    var mapped = MapType(additional, resolving);
                    var mappedName = mapped.AlwaysNullable ? mapped.Name + "?" : mapped.Name;
                    return new CsType($"Dictionary<string, {mappedName}>", IsReference: true, AlwaysNullable: false);
                }

                return new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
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
    /// The schema a position names, resolved the way <see cref="MapType"/> resolves it: a direct
    /// <c>$ref</c>, the first <c>$ref</c> an <c>allOf</c> carries (the form the sibling wrap
    /// writes), or the discriminated base a union is typed as.
    /// </summary>
    private SchemaInfo? ReferencedSchema(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (ReferenceOf(schema) is { } direct)
        {
            return _spec.SchemaOf(direct);
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (ReferenceOf(part) is { } composed && _spec.SchemaOf(composed) is { } target)
                {
                    return target;
                }
            }
        }

        return _spec.UnionBase(schema);
    }

    /// <summary>
    /// A schema is read-only when its own root says so or when an <c>allOf</c> base it composes
    /// does: <c>readOnly</c> is an annotation, and a composed instance carries it.
    /// </summary>
    private bool IsReadOnly(SchemaInfo? schema) =>
        IsReadOnly(schema, new HashSet<string>(StringComparer.Ordinal));

    private bool IsReadOnly(SchemaInfo? schema, HashSet<string> seen)
    {
        if (schema is null || !seen.Add(schema.Name))
        {
            return false;
        }

        if (schema.ReadOnly)
        {
            return true;
        }

        if (schema.BaseName is not null &&
            _spec.ByName.TryGetValue(schema.BaseName, out var parent) &&
            IsReadOnly(parent, seen))
        {
            return true;
        }

        return schema.ExtraBaseReferences.Any(reference =>
            _spec.SchemaOf(reference) is { } further && IsReadOnly(further, seen));
    }

    private static string? ReferenceOf(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("$ref", out var reference) &&
        reference.ValueKind == JsonValueKind.String
            ? reference.GetString()
            : null;

    private static string? AllowedValues(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("enum", out var allowed) &&
        allowed.ValueKind == JsonValueKind.Array &&
        allowed.GetArrayLength() > 0
            ? "Allowed values: " + string.Join(", ", allowed.EnumerateArray()
                .Select(static value => value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : value.GetRawText())) + "."
            : null;

    private static string TypeName(string schemaName) => Naming.Pascal(schemaName);
}