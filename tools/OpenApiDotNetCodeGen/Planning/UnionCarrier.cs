using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The type a union with no discriminated base is carried by: one class per document, named once
/// here so the positions that read it and the file that declares it cannot disagree. The name is
/// kept clear of the document's own models, because a document is free to declare a schema whose
/// class a preferred name would collide with.
/// </summary>
internal sealed class UnionCarrier
{
    /// <summary>The name a document that declares nothing of the sort gets.</summary>
    private const string Preferred = "UnionValue";

    private UnionCarrier(string name) => Name = name;

    /// <summary>Names the carrier against the models <paramref name="schemas"/> declare.</summary>
    public static UnionCarrier Of(IReadOnlyList<SchemaInfo> schemas) => new(Pick(schemas));

    /// <summary>The name every union position is typed as.</summary>
    public string Name { get; }

    /// <summary>
    /// True once a position has read the name, so a document that declares no union writes no
    /// file for one.
    /// </summary>
    public bool Named { get; private set; }

    /// <summary>Names the carrier at a union position, and answers the name it settled.</summary>
    public string Note()
    {
        Named = true;
        return Name;
    }

    private static string Pick(IReadOnlyList<SchemaInfo> schemas)
    {
        var taken = new HashSet<string>(
            schemas.Select(static schema => Naming.Pascal(schema.Name)),
            StringComparer.Ordinal);
        var name = Preferred;
        var suffix = 2;
        while (taken.Contains(name))
        {
            name = Preferred + suffix.ToString(CultureInfo.InvariantCulture);
            suffix += 1;
        }

        return name;
    }
}