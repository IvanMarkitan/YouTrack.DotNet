namespace OpenApiDotNetCodeGen;

/// <summary>
/// The C# name a model writes one of its members under. The emitter decides that name from the
/// property's JSON name, the class name and the names already taken — including the ones a base
/// declares — so a pointer a link walks reads the member the caller sees rather than a guess.
/// </summary>
internal static class ModelMembers
{
    /// <summary>
    /// The member a model writes for one JSON name, following the base chain when the model itself
    /// declares none, or <see langword="null"/> when no class of the chain carries it.
    /// </summary>
    internal static string? Name(SchemaInfo schema, string jsonName, DocumentPlan document) =>
        Of(schema, jsonName, document) ??
        Ancestors(schema, document)
            .Select(ancestor => Of(ancestor, jsonName, document))
            .FirstOrDefault(static name => name is not null);

    /// <summary>
    /// The members a model's own class declares, in document order, each named the way the emitter
    /// names it: a skipping name is kept out of the running exactly as the emitter skips it.
    /// </summary>
    private static string? Of(SchemaInfo schema, string jsonName, DocumentPlan document)
    {
        var shape = document.Shapes.Primary(schema.Name);
        var inherited = InheritedNames(schema, document);
        var polymorphic = Polymorphic(schema, document);
        var used = new HashSet<string>(inherited, StringComparer.Ordinal);
        foreach (var property in schema.Properties)
        {
            if ((polymorphic && property.JsonName == "$type") ||
                inherited.Contains(property.JsonName) ||
                !ModelShapes.Keeps(property, shape))
            {
                continue;
            }

            var name = Naming.Property(property.JsonName);
            if (name == schema.TypeName)
            {
                name += "_";
            }

            while (!used.Add(name))
            {
                name += "_";
            }

            if (string.Equals(property.JsonName, jsonName, StringComparison.Ordinal))
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>
    /// The JSON names the base chain already writes, so the class declares none of them twice. A
    /// member a base's own shape leaves out is not inherited.
    /// </summary>
    private static HashSet<string> InheritedNames(SchemaInfo schema, DocumentPlan document) =>
        new(
            Ancestors(schema, document).SelectMany(parent => parent.Properties
                .Where(property => ModelShapes.Keeps(property, document.Shapes.Primary(parent.Name)))
                .Select(static property => property.JsonName)),
            StringComparer.Ordinal);

    /// <summary>
    /// True when the class is a polymorphic root, whose discriminator member the emitter writes
    /// through its attribute rather than as a property of its own.
    /// </summary>
    private static bool Polymorphic(SchemaInfo schema, DocumentPlan document) =>
        schema.Children.Count > 0 && Discriminator(schema, document) is not null;

    private static string? Discriminator(SchemaInfo schema, DocumentPlan document)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = schema;
        while (seen.Add(current.Name))
        {
            if (current.DiscriminatorProperty is not null)
            {
                return current.DiscriminatorProperty;
            }

            if (current.BaseName is null || document.ByName.GetValueOrDefault(current.BaseName) is not { } parent)
            {
                return null;
            }

            current = parent;
        }

        return null;
    }

    /// <summary>The base chain of a model, nearest first, stopping at a repeat.</summary>
    private static IEnumerable<SchemaInfo> Ancestors(SchemaInfo schema, DocumentPlan document)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { schema.Name };
        var current = schema.BaseName;
        while (current is not null &&
            document.ByName.TryGetValue(current, out var parent) &&
            seen.Add(parent.Name))
        {
            yield return parent;
            current = parent.BaseName;
        }
    }
}