using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The side of the wire a shape is written for. A request leaves out the members the server
/// supplies, and a response leaves out the ones only a caller writes.
/// </summary>
internal enum WireSide
{
    /// <summary>A value a caller sends: it carries no read-only member but the id one names an entity by.</summary>
    Request,

    /// <summary>A value the server answers: it carries no write-only member.</summary>
    Response,
}

/// <summary>
/// The shape each model carries on each side of the wire. One class per schema is the rule, and a
/// class an operation names on both sides is the exception: the response side keeps the class the
/// document declares, without the members only a caller writes, and the request side gets a second
/// class named after it that leaves out the members only the server writes. Both classes are derived
/// from the same document, so they differ by exactly the members a side cannot carry.
/// </summary>
/// <remarks>
/// Only an operation root is written in its side's shape. A member keeps the class the document
/// declares, because a nested object is usually a reference by identity — a body that names a
/// project holds its <c>id</c>, and a flag that made that id unwritable would make a documented
/// body inexpressible. A model no operation names stays whole, and so does one only one side
/// names when it carries no flag: there is no other shape to differ from.
/// A base a split model inherits from is split too when it carries a flag of its own, so the
/// request class derives from the base's request class and cannot inherit a member a request must
/// not send.
/// </remarks>
internal sealed class ModelShapes
{
    /// <summary>The suffix the request-side class of a split model takes.</summary>
    private const string RequestSuffix = "Request";

    private readonly ModelDirection _direction;
    private readonly IReadOnlyDictionary<string, string> _typeNames;
    private readonly Dictionary<string, string> _requestTypes;

    private ModelShapes(
        ModelDirection direction,
        IReadOnlyDictionary<string, string> typeNames,
        Dictionary<string, string> requestTypes)
    {
        _direction = direction;
        _typeNames = typeNames;
        _requestTypes = requestTypes;
    }

    /// <summary>
    /// Reads the direction every operation root was given and answers the settled shapes: the
    /// request-side class of every split model, and the side each declared class is written for.
    /// </summary>
    public static ModelShapes From(Spec spec, ModelDirection direction) =>
        new(
            direction,
            spec.Schemas.ToDictionary(
                static schema => schema.Name,
                static schema => schema.TypeName,
                StringComparer.Ordinal),
            RequestTypeNames(spec, Split(spec, direction)));

    /// <summary>
    /// The shape the class the document declares is written in: the response one for a model that
    /// has a request-side class beside it — that class is the base of the response one, so it must
    /// not carry a member only a caller writes — and for a model an answer names; the request one
    /// for a model only a body names; and every member for a model no operation names.
    /// </summary>
    public WireSide? Primary(string schemaName)
    {
        var name = _typeNames.GetValueOrDefault(schemaName) ?? Naming.Pascal(schemaName);
        if (_requestTypes.ContainsKey(name) || _direction.IsResponse(name))
        {
            return WireSide.Response;
        }

        return _direction.IsBody(name) ? WireSide.Request : null;
    }

    /// <summary>The request-side class of a primary class, or <see langword="null"/> when it has none.</summary>
    public string? RequestType(string typeName) => _requestTypes.GetValueOrDefault(typeName);

    /// <summary>The class the side writes, given the class the document declares.</summary>
    public string Type(string typeName, WireSide? side) =>
        side is WireSide.Request ? _requestTypes.GetValueOrDefault(typeName) ?? typeName : typeName;

    /// <summary>Every request-side class, so the serializer metadata can name each of them.</summary>
    public IReadOnlyCollection<string> RequestTypes => _requestTypes.Values;

    /// <summary>True when the side writes the member of a shape in <paramref name="shape"/>.</summary>
    public static bool Keeps(PropertyInfo property, WireSide? shape) =>
        shape is not { } side || !Drops(property, side);

    /// <summary>The members of one side: a request leaves the read-only ones out and a response the write-only ones.</summary>
    private static bool Drops(PropertyInfo property, WireSide side) =>
        side is WireSide.Request
            ? property.ReadOnly && !IsIdentity(property)
            : property.WriteOnly;

    /// <summary>
    /// True when the member is the identity a body names an existing entity by. A link body holds
    /// the id of the issue to link and a tag attachment the id of the tag, and the server accepts
    /// one even when the document marks it read-only: the flag describes the value the server
    /// assigns on creation, not a field a caller can never write.
    /// </summary>
    private static bool IsIdentity(PropertyInfo property) =>
        string.Equals(property.JsonName, "id", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The models an operation names on both sides whose own or inherited members separate the two
    /// shapes, together with every base they derive from that carries a flag of its own. A
    /// request-side class inherits the request-side class of its base, so a base whose shape drops
    /// a member needs one too: without it the member would come back through the inheritance and a
    /// request would carry what the server owns.
    /// </summary>
    private static HashSet<string> Split(Spec spec, ModelDirection direction) =>
        new(
            Roots(spec, direction)
                .SelectMany(schema => Chain(spec, schema).Where(ancestor => Carries(spec, ancestor)))
                .Select(static schema => schema.Name),
            StringComparer.Ordinal);

    /// <summary>The models an operation names as both a body and an answer, and whose shape a flag separates.</summary>
    private static IEnumerable<SchemaInfo> Roots(Spec spec, ModelDirection direction) =>
        spec.Schemas
            .Where(static schema => schema.Root is SchemaRoot.Class)
            .Where(schema => BothSides(direction, schema) && Carries(spec, schema));

    private static bool BothSides(ModelDirection direction, SchemaInfo schema)
    {
        var type = schema.TypeName;
        return direction.IsBody(type) && direction.IsResponse(type);
    }

    /// <summary>
    /// True when a member of the model or of a base it inherits from carries a direction flag. A
    /// member the base declares is part of the model's own shape, so a flag there splits it too.
    /// </summary>
    private static bool Carries(Spec spec, SchemaInfo schema)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = schema;
        while (seen.Add(current.Name))
        {
            if (current.Properties.Any(static property => property.ReadOnly || property.WriteOnly))
            {
                return true;
            }

            if (current.BaseName is null || spec.ByName.GetValueOrDefault(current.BaseName) is not { } parent)
            {
                return false;
            }

            current = parent;
        }

        return false;
    }

    /// <summary>A schema and every base it derives from, nearest first, stopping at a repeat.</summary>
    private static IEnumerable<SchemaInfo> Chain(Spec spec, SchemaInfo schema)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = schema;
        while (seen.Add(current.Name))
        {
            yield return current;

            if (current.BaseName is null || spec.ByName.GetValueOrDefault(current.BaseName) is not { } parent)
            {
                yield break;
            }

            current = parent;
        }
    }

    /// <summary>
    /// Names the request-side class of every split model, in the document's own order: the primary
    /// name with the suffix, numbered when a class already holds that name.
    /// </summary>
    private static Dictionary<string, string> RequestTypeNames(Spec spec, HashSet<string> split)
    {
        var taken = new HashSet<string>(
            spec.Schemas.Select(static schema => schema.TypeName),
            StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var schema in spec.Schemas.Where(schema => split.Contains(schema.Name)))
        {
            var primary = schema.TypeName;
            var stem = primary + RequestSuffix;
            var candidate = stem;
            for (var suffix = 2; !taken.Add(candidate); suffix++)
            {
                candidate = stem + suffix.ToString(CultureInfo.InvariantCulture);
            }

            names[primary] = candidate;
        }

        return names;
    }
}