using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Turns the document's schemas into one file each. It keeps nothing between calls: the spec, the
/// typer, the plan and the settings arrive as arguments, and the warnings it produces come back with
/// the files rather than being appended to a list it was handed.
/// </summary>
internal static class ModelEmitter
{
    public static (IReadOnlyList<GeneratedSource> Sources, IReadOnlyList<string> Warnings) Emit(
        Spec spec,
        string directory,
        ModelPlan plan,
        CodeGenSettings settings)
    {
        var context = new Context(spec, new SchemaTyper(spec), plan, settings, directory);
        var warnings = new List<string>();
        var sources = new List<GeneratedSource>();
        foreach (var schema in spec.Schemas)
        {
            if (schema.Root is SchemaRoot.Class)
            {
                sources.Add(Render(context, schema, warnings));
            }
        }

        return (sources, warnings);
    }

    private static GeneratedSource Render(Context context, SchemaInfo schema, List<string> warnings)
    {
        var writer = CodeWriter.Empty;
        writer = writer.WithLine(string.IsNullOrWhiteSpace(schema.Description)
            ? $"/// <summary>Model for the <c>{Naming.Xml(schema.Name)}</c> schema.</summary>"
            : $"/// <summary>{Naming.Summary(schema.Description)}</summary>");

        var derived = context.Plan.Roots.GetValueOrDefault(schema.Name);
        var polymorphic = derived is not null;

        WarnAboutFurtherDiscriminatorBases(context, schema, warnings);
        if (derived is not null)
        {
            writer = writer.WithLine(
                $"[JsonPolymorphic(TypeDiscriminatorPropertyName = \"{Naming.Literal(derived.Property)}\")]");
            foreach (var (type, value) in derived.Types)
            {
                writer = writer.WithLine($"[JsonDerivedType(typeof({type}), \"{Naming.Literal(value)}\")]");
            }

            warnings.AddRange(derived.Warnings);
        }

        if (schema.Deprecated)
        {
            writer = writer.WithLine(Deprecation.Attribute);
        }

        var name = TypeName(schema.Name);
        var baseName = schema.BaseReference is null
            ? null
            : context.Spec.TypeNameOf(schema.BaseReference);
        writer = writer.WithBlock(
            baseName is null ? $"public partial class {name}" : $"public partial class {name} : {baseName}",
            body => WriteProperties(body, context, schema, name, polymorphic));
        var domain = context.Settings.ModelDomain(name);
        if (context.Settings.ModelDomainMissed?.Invoke(name) == true)
        {
            warnings.Add($"no model domain for {schema.Name}; writing it to {domain}.");
        }

        return GeneratedFile.Render(
            writer,
            Path.Combine(context.Directory, domain, context.Settings.FileName(name)),
            context.Settings.ContractsNamespace,
            NamesObsoleteModel(context, schema, derived));
    }

    /// <summary>
    /// True when the file names a type the document deprecates: its own class, a base it derives
    /// from, a descendant its discriminator attribute names, or a property typed with one.
    /// </summary>
    private static bool NamesObsoleteModel(Context context, SchemaInfo schema, DerivedPlan? derived) =>
        schema.Deprecated ||
        (schema.BaseReference is { } baseReference &&
            context.Spec.SchemaOf(baseReference)?.Deprecated == true) ||
        (derived is not null && derived.Descendants.Any(descendant =>
            context.Spec.ByName.GetValueOrDefault(descendant)?.Deprecated == true)) ||
        schema.Properties.Any(property => Deprecation.NamesDeprecatedModel(context.Spec, property.Schema));

    private static CodeWriter WriteProperties(
        CodeWriter writer,
        Context context,
        SchemaInfo schema,
        string className,
        bool polymorphic)
    {
        var inherited = InheritedPropertyNames(context, schema);
        var used = new HashSet<string>(inherited, StringComparer.Ordinal);
        var wrote = false;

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

            if (wrote)
            {
                writer = writer.WithLine();
            }

            wrote = true;

            var name = Naming.Property(property.JsonName);
            if (name == className)
            {
                name += "_";
            }

            while (!used.Add(name))
            {
                name += "_";
            }

            var type = context.Typer.Map(property.Schema, inline: property.Model);
            var optional = !property.Required || property.Nullable || type is CsType.RawJson;
            var typeName = optional ? type.Text + "?" : type.Text;
            var initializer = !optional && HoldsReference(type) ? " = default!;" : string.Empty;

            writer = writer.WithLine(string.IsNullOrWhiteSpace(property.Description)
                ? $"/// <summary>The <c>{Naming.Xml(property.JsonName)}</c> field.</summary>"
                : $"/// <summary>{Naming.Summary(property.Description)}</summary>");

            // A $ref carries nothing of its own, so the value it names keeps its own direction
            // flags and allowed values: the component root is where a document usually says them.
            var referenced = ReferencedSchema(context, property.Schema);

            var remarks = new List<string>();
            if (property.ReadOnly || Carries(context, referenced, static schema => schema.ReadOnly))
            {
                remarks.Add("Read-only.");
            }

            if (property.WriteOnly || Carries(context, referenced, static schema => schema.WriteOnly))
            {
                remarks.Add("Write-only.");
            }

            var allowed = AllowedValues(property.Schema) ??
                (referenced is null ? null : AllowedValues(referenced.Shape));
            if (allowed is not null)
            {
                remarks.Add(allowed);
            }

            if (remarks.Count > 0)
            {
                writer = writer.WithLine($"/// <remarks>{Naming.Xml(string.Join(' ', remarks))}</remarks>");
            }

            if (property.Deprecated || referenced?.Deprecated == true)
            {
                writer = writer.WithLine(Deprecation.Attribute);
            }

            writer = writer.WithLine($"[JsonPropertyName(\"{Naming.Literal(property.JsonName)}\")]");
            writer = writer.WithLine($"public {typeName} {name} {{ get; set; }}{initializer}");
        }

        return writer;
    }

    /// <summary>
    /// True when a required member of this type needs a <c>= default!;</c> initializer: every C#
    /// reference type does — a model, a list, a map and the string scalar — and no value type does.
    /// </summary>
    private static bool HoldsReference(CsType type) =>
        type is CsType.Model or CsType.List or CsType.Map ||
            type is CsType.Scalar { Kind: CsType.ScalarKind.String };

    private static HashSet<string> InheritedPropertyNames(Context context, SchemaInfo schema)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var current = schema.BaseName;
        while (current is not null && context.Spec.ByName.TryGetValue(current, out var parent))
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
    private static void WarnAboutFurtherDiscriminatorBases(
        Context context,
        SchemaInfo schema,
        List<string> warnings)
    {
        if (schema.ExtraBaseReferences.Count == 0)
        {
            return;
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in schema.ExtraBaseReferences)
        {
            if (context.Spec.SchemaOf(reference) is { } source)
            {
                WarnAboutFurtherBase(context, schema, source, visited, reported, warnings);
            }
        }
    }

    private static void WarnAboutFurtherBase(
        Context context,
        SchemaInfo owner,
        SchemaInfo source,
        HashSet<string> visited,
        HashSet<string> reported,
        List<string> warnings)
    {
        if (!visited.Add(source.Name))
        {
            return;
        }

        if (source.DiscriminatorProperty is not null &&
            !DerivesFrom(context, owner, source.Name) &&
            reported.Add(source.Name))
        {
            warnings.Add(
                $"{owner.Name}: further allOf base {source.Name} carries a discriminator, but a C# " +
                $"class has one base; {source.Name} gets no subtype for {owner.Name}.");
        }

        if (source.BaseReference is not null &&
            context.Spec.SchemaOf(source.BaseReference) is { } parent)
        {
            WarnAboutFurtherBase(context, owner, parent, visited, reported, warnings);
        }

        foreach (var inherited in source.ExtraBaseReferences)
        {
            if (context.Spec.SchemaOf(inherited) is { } further)
            {
                WarnAboutFurtherBase(context, owner, further, visited, reported, warnings);
            }
        }
    }

    /// <summary>True when <paramref name="name"/> is one of the C# bases of <paramref name="schema"/>.</summary>
    private static bool DerivesFrom(Context context, SchemaInfo schema, string name)
    {
        var current = schema.BaseName;
        while (current is not null && context.Spec.ByName.TryGetValue(current, out var parent))
        {
            if (string.Equals(parent.Name, name, StringComparison.Ordinal))
            {
                return true;
            }

            current = parent.BaseName;
        }

        return false;
    }

    /// <summary>
    /// The schema a position names, resolved the way <see cref="SchemaTyper.Map"/> resolves it: a direct
    /// <c>$ref</c>, the first <c>$ref</c> an <c>allOf</c> carries (the form the sibling wrap
    /// writes), or the discriminated base a union is typed as.
    /// </summary>
    private static SchemaInfo? ReferencedSchema(Context context, JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (ReferenceOf(schema) is { } direct)
        {
            return context.Spec.SchemaOf(direct);
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (ReferenceOf(part) is { } composed && context.Spec.SchemaOf(composed) is { } target)
                {
                    return target;
                }
            }
        }

        return context.Spec.UnionBase(schema);
    }

    /// <summary>
    /// A schema carries a direction flag when its own root says so or when an <c>allOf</c> base it
    /// composes does: the flag is an annotation, and a composed instance carries it.
    /// </summary>
    private static bool Carries(Context context, SchemaInfo? schema, Func<SchemaInfo, bool> flag) =>
        Carries(context, schema, flag, new HashSet<string>(StringComparer.Ordinal));

    private static bool Carries(
        Context context,
        SchemaInfo? schema,
        Func<SchemaInfo, bool> flag,
        HashSet<string> seen)
    {
        if (schema is null || !seen.Add(schema.Name))
        {
            return false;
        }

        if (flag(schema))
        {
            return true;
        }

        if (schema.BaseName is not null &&
            context.Spec.ByName.TryGetValue(schema.BaseName, out var parent) &&
            Carries(context, parent, flag, seen))
        {
            return true;
        }

        return schema.ExtraBaseReferences.Any(reference =>
            context.Spec.SchemaOf(reference) is { } further && Carries(context, further, flag, seen));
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

    /// <summary>The inputs one run reads, carried together so no method reaches for a field.</summary>
    private sealed record Context(
        Spec Spec,
        SchemaTyper Typer,
        ModelPlan Plan,
        CodeGenSettings Settings,
        string Directory);
}