namespace OpenApiDotNetCodeGen;

/// <summary>
/// What the model stage needs to know before it emits, decided once from the document: the
/// discriminator value each schema answers to, and — for every polymorphic root — the subtypes its
/// attribute names, with a duplicate value renamed here rather than while the files are written.
/// </summary>
internal sealed record ModelPlan(
    IReadOnlyDictionary<string, string> DiscriminatorValues,
    IReadOnlyDictionary<string, DerivedPlan> Roots)
{
    public static ModelPlan From(Spec spec)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var schema in spec.Schemas)
        {
            foreach (var (value, target) in schema.DiscriminatorMapping)
            {
                if (spec.ByName.ContainsKey(target))
                {
                    values.TryAdd(target, value);
                }
            }
        }

        var roots = new Dictionary<string, DerivedPlan>(StringComparer.Ordinal);
        foreach (var schema in spec.Schemas)
        {
            if (EffectiveDiscriminator(spec, schema) is not { } property || schema.Children.Count == 0)
            {
                continue;
            }

            roots[schema.Name] = Derive(spec, values, schema, property);
        }

        return new ModelPlan(values, roots);
    }

    private static DerivedPlan Derive(
        Spec spec,
        IReadOnlyDictionary<string, string> values,
        SchemaInfo root,
        string property)
    {
        var descendants = Descendants(spec, root);
        var types = new List<DerivedType>();
        var warnings = new List<string>();

        // The document names the base itself in the discriminator — a User-typed property carries
        // "$type": "User" — so the base answers to its own value before any subtype does.
        var own = values.GetValueOrDefault(root.Name, root.Name);
        var used = new HashSet<string>(StringComparer.Ordinal) { own, property };
        types.Add(new DerivedType(Naming.Pascal(root.Name), own));
        foreach (var descendant in descendants)
        {
            var value = values.GetValueOrDefault(descendant, descendant);
            if (!used.Add(value))
            {
                var assigned = descendant;
                for (var suffix = 2; !used.Add(assigned); suffix++)
                {
                    assigned = $"{descendant}_{suffix}";
                }

                warnings.Add(
                    $"duplicate discriminator value '{value}' under {root.Name}; using '{assigned}' instead.");
                value = assigned;
            }

            types.Add(new DerivedType(Naming.Pascal(descendant), value));
        }

        return new DerivedPlan(property, descendants, types, warnings);
    }

    private static string? EffectiveDiscriminator(Spec spec, SchemaInfo schema)
    {
        var current = schema;
        while (current is not null)
        {
            if (current.DiscriminatorProperty is not null)
            {
                return current.DiscriminatorProperty;
            }

            current = current.BaseName is not null && spec.ByName.TryGetValue(current.BaseName, out var parent)
                ? parent
                : null;
        }

        return null;
    }

    private static List<string> Descendants(Spec spec, SchemaInfo root)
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
            if (spec.ByName.TryGetValue(name, out var schema))
            {
                foreach (var child in schema.Children.OrderBy(static child => child, StringComparer.Ordinal))
                {
                    queue.Enqueue(child);
                }
            }
        }

        return result;
    }
}

/// <summary>
/// One polymorphic root: the property that names the type, its subtypes in the order the attribute
/// lists them, and what a duplicate value had to be renamed to.
/// </summary>
internal sealed record DerivedPlan(
    string Property,
    IReadOnlyList<string> Descendants,
    IReadOnlyList<DerivedType> Types,
    IReadOnlyList<string> Warnings);

internal sealed record DerivedType(string Type, string Value);