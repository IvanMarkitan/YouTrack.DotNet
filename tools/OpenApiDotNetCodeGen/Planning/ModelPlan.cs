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
        var values = spec.Schemas
            .SelectMany(static schema => schema.DiscriminatorMapping)
            .Where(pair => spec.ByName.ContainsKey(pair.Value))
            .GroupBy(static pair => pair.Value, StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => group.First().Key,
                StringComparer.Ordinal);

        var roots = spec.Schemas
            .Select(schema => (Schema: schema, Property: EffectiveDiscriminator(spec, schema)))
            .Where(static root => root.Property is not null && root.Schema.Children.Count > 0)
            .ToDictionary(
                static root => root.Schema.Name,
                root => Derive(spec, values, root.Schema, root.Property!),
                StringComparer.Ordinal);

        return new ModelPlan(values, roots);
    }

    private static DerivedPlan Derive(
        Spec spec,
        IReadOnlyDictionary<string, string> values,
        SchemaInfo root,
        string property)
    {
        var descendants = Descendants(spec, root);
        // The document names the base itself in the discriminator — a User-typed property carries
        // "$type": "User" — so the base answers to its own value before any subtype does.
        var own = values.GetValueOrDefault(root.Name, root.Name);
        var seed = (
            Types: new List<DerivedType> { new(Naming.Pascal(root.Name), own) },
            Warnings: new List<string>(),
            Used: new HashSet<string>(StringComparer.Ordinal) { own, property });

        var (types, warnings, _) = descendants.Aggregate(seed, (state, descendant) =>
        {
            var value = values.GetValueOrDefault(descendant, descendant);
            if (!state.Used.Add(value))
            {
                var assigned = descendant;
                for (var suffix = 2; !state.Used.Add(assigned); suffix++)
                {
                    assigned = $"{descendant}_{suffix}";
                }

                state.Warnings.Add(
                    $"duplicate discriminator value '{value}' under {root.Name}; using '{assigned}' instead.");
                value = assigned;
            }

            state.Types.Add(new DerivedType(Naming.Pascal(descendant), value));
            return state;
        });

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
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return Levels(spec, root.Children.OrderBy(static name => name, StringComparer.Ordinal), seen).ToList();
    }

    /// <summary>
    /// One breadth-first level of the subtype tree, in the order the document lists it: a parent's
    /// children stay together and sorted, and the next level follows in the same parent order.
    /// </summary>
    private static IEnumerable<string> Levels(Spec spec, IEnumerable<string> names, HashSet<string> seen)
    {
        var level = names.Where(seen.Add).ToList();
        return level.Count == 0
            ? Enumerable.Empty<string>()
            : level.Concat(Levels(
                spec,
                level.SelectMany(name => spec.ByName.TryGetValue(name, out var schema)
                    ? schema.Children.OrderBy(static child => child, StringComparer.Ordinal)
                    : Enumerable.Empty<string>()),
                seen));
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