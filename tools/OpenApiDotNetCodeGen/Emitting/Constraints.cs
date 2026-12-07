using System.Globalization;
using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Reads the JSON Schema keywords that constrain a value rather than name its type. A keyword a
/// data annotation can state becomes one attribute on the member; the rest become a sentence in
/// the member's remarks, because a guard would need a validator the generated tree does not carry,
/// while dropping the keyword loses what the document says a value may be.
/// </summary>
internal static class Constraints
{
    /// <summary>
    /// The attributes and the remark sentences one position carries, and the value a <c>const</c>
    /// pins it to when that value can be written as the member's own literal.
    /// </summary>
    internal sealed record Clauses(
        IReadOnlyList<string> Attributes,
        IReadOnlyList<string> Remarks,
        string? Literal = null);

    /// <summary>
    /// The clauses a position carries. <paramref name="schema"/> is the position as written and is
    /// read through a <c>$ref</c> it names, so a keyword written at a component's root reaches the
    /// member the way the direction flags there do, and through an <c>allOf</c> part, which is
    /// where the patch puts a reference written beside other keywords. <paramref name="type"/> is
    /// the C# type the position is written as, so a length reaches only a text or a collection and
    /// a bound only a number.
    /// </summary>
    public static Clauses Of(JsonElement schema, CsType type, DocumentPlan source)
    {
        var lookup = new Lookup(source, new HashSet<string>(StringComparer.Ordinal));
        var exclusive = Exclusive(schema, lookup);
        var format = Format(schema, type, lookup);
        var numeric = Numeric(type);
        var pinned = Const(schema, type, lookup);
        return new Clauses(
            [
                .. numeric is not null && !exclusive.Any ? Bounds(numeric, schema, lookup) : [],
                .. Lengths(schema, type, lookup),
                .. Pattern(schema, type, lookup),
                .. format.Attributes,
            ],
            [
                .. exclusive.Remarks,
                .. format.Remarks,
                .. Multiples(schema, lookup),
                .. Uniqueness(schema, type, lookup),
                .. Arity(schema, lookup),
                .. Properties(schema, lookup),
                .. Not(schema, lookup),
                .. pinned.Remarks,
            ],
            pinned.Literal);
    }

    /// <summary>
    /// The value a position pins with <c>const</c>. A value the member's own type can spell becomes
    /// the literal the member is initialized to; one it cannot — a null, an object or an array —
    /// becomes a sentence in the remarks instead, so the keyword is never dropped.
    /// </summary>
    private static (string? Literal, IReadOnlyList<string> Remarks) Const(
        JsonElement schema,
        CsType type,
        Lookup lookup)
    {
        if (Find(schema, "const", lookup) is not { } value)
        {
            return (null, []);
        }

        return Literal(value, type) is { } literal
            ? (literal, [])
            : (null, [$"The value is fixed at {Compact(value)}."]);
    }

    /// <summary>
    /// A <c>const</c> value written the way the member's C# type reads it: a quoted and escaped text,
    /// the boolean keyword, or a number in the culture the emitted tree parses.
    /// </summary>
    private static string? Literal(JsonElement value, CsType type) => type switch
    {
        CsType.Scalar { Kind: CsType.ScalarKind.String } when value.ValueKind == JsonValueKind.String =>
            $"\"{Naming.Literal(value.GetString()!)}\"",
        CsType.Scalar { Kind: CsType.ScalarKind.Bool } when
            value.ValueKind is JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
        CsType.Scalar { Kind: CsType.ScalarKind.Int } when
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) =>
            number.ToString(CultureInfo.InvariantCulture),
        CsType.Scalar { Kind: CsType.ScalarKind.Long } when
            value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var wide) =>
            wide.ToString(CultureInfo.InvariantCulture),
        CsType.Scalar { Kind: CsType.ScalarKind.Double } when
            value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var real) =>
            real.ToString("R", CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>
    /// The exclusive bounds a position carries, as the sentences naming them. A 3.0 document
    /// spells the exclusion as a boolean beside <c>minimum</c> and a 3.1 one as the number itself,
    /// so both are read; an exclusive bound is a remark rather than a <c>Range</c>, because the
    /// range attribute compares inclusively and would accept the value the document excludes.
    /// </summary>
    private static (bool Any, IReadOnlyList<string> Remarks) Exclusive(JsonElement schema, Lookup lookup)
    {
        var minimum = Number(schema, "minimum", lookup);
        var maximum = Number(schema, "maximum", lookup);
        var lower = Number(schema, "exclusiveMinimum", lookup) ??
            (True(schema, "exclusiveMinimum", lookup) ? minimum : null);
        var upper = Number(schema, "exclusiveMaximum", lookup) ??
            (True(schema, "exclusiveMaximum", lookup) ? maximum : null);
        var remarks = new List<string>(2);
        if (lower is { } greater)
        {
            remarks.Add($"The value is greater than {Spell(greater)}.");
        }

        if (upper is { } less)
        {
            remarks.Add($"The value is less than {Spell(less)}.");
        }

        return (remarks.Count > 0, remarks);
    }

    /// <summary>
    /// A numeric position's inclusive bounds as one <c>Range</c>. The number is compared to the
    /// type the member is written as, so an integer bound is rounded inward and a side the document
    /// leaves open becomes the type's own extreme rather than being dropped.
    /// </summary>
    private static IReadOnlyList<string> Bounds(string numeric, JsonElement schema, Lookup lookup)
    {
        var minimum = Number(schema, "minimum", lookup);
        var maximum = Number(schema, "maximum", lookup);
        return minimum is null && maximum is null
            ? []
            : [$"[Range(typeof({numeric}), \"{Bound(minimum, numeric, lower: true)}\", " +
               $"\"{Bound(maximum, numeric, lower: false)}\")]"];
    }

    /// <summary>A bound as the text the range attribute parses, or the type's extreme when that side is open.</summary>
    private static string Bound(decimal? value, string numeric, bool lower) => value is { } number
        ? SpellBounded(numeric == "double" ? number : lower ? Math.Ceiling(number) : Math.Floor(number), numeric)
        : Extreme(numeric, lower);

    private static string Extreme(string numeric, bool lower) => numeric switch
    {
        "int" => (lower ? int.MinValue : int.MaxValue).ToString(CultureInfo.InvariantCulture),
        "long" => (lower ? long.MinValue : long.MaxValue).ToString(CultureInfo.InvariantCulture),
        _ => (lower ? double.MinValue : double.MaxValue).ToString("R", CultureInfo.InvariantCulture),
    };

    /// <summary>A bound written the way the member's own type parses it, clamped to that type's range.</summary>
    private static string SpellBounded(decimal value, string numeric) => numeric switch
    {
        "int" => ((int)Clamp(value, int.MinValue, int.MaxValue)).ToString(CultureInfo.InvariantCulture),
        "long" => ((long)Clamp(value, long.MinValue, long.MaxValue)).ToString(CultureInfo.InvariantCulture),
        _ => ((double)value).ToString("R", CultureInfo.InvariantCulture),
    };

    /// <summary>The core library the generator also targets has no clamp, and a bound outside the type would not parse.</summary>
    private static decimal Clamp(decimal value, decimal low, decimal high) =>
        value < low ? low : value > high ? high : value;

    /// <summary>
    /// A text's length or a collection's item count as the annotations that carry it. A closed range
    /// on a text is one <c>StringLength</c>, because the other two attributes do not combine on one
    /// member; a collection takes <c>MinLength</c> and <c>MaxLength</c>.
    /// </summary>
    private static IReadOnlyList<string> Lengths(JsonElement schema, CsType type, Lookup lookup)
    {
        var text = type is CsType.Scalar { Kind: CsType.ScalarKind.String };
        if (!text && type is not (CsType.List or CsType.Map))
        {
            return [];
        }

        var minimum = Whole(schema, text ? "minLength" : "minItems", lookup);
        var maximum = Whole(schema, text ? "maxLength" : "maxItems", lookup);
        return (minimum, maximum) switch
        {
            ({ } low, { } high) when text => [$"[StringLength({high}, MinimumLength = {low})]"],
            ({ } low, { } high) => [$"[MinLength({low})]", $"[MaxLength({high})]"],
            ({ } low, null) => [$"[MinLength({low})]"],
            (null, { } high) => [$"[MaxLength({high})]"],
            _ => [],
        };
    }

    /// <summary>A text's <c>pattern</c> as the regular expression a validator enforces.</summary>
    private static IReadOnlyList<string> Pattern(JsonElement schema, CsType type, Lookup lookup) =>
        type is CsType.Scalar { Kind: CsType.ScalarKind.String } &&
        Find(schema, "pattern", lookup) is { ValueKind: JsonValueKind.String } pattern &&
        pattern.GetString() is { Length: > 0 } text
            ? [$"[RegularExpression(\"{Naming.Literal(text)}\")]"]
            : [];

    /// <summary>
    /// A declared format as the <c>DataType</c> the member carries, or — where the annotations have
    /// no member for it — as a sentence naming it. A format the C# type already spells is not
    /// restated, and the C# type itself is not narrowed to a date: a format is a hint about the
    /// value, and re-typing a text would change what the wire carries rather than what the member
    /// says about it.
    /// </summary>
    private static Clauses Format(JsonElement schema, CsType type, Lookup lookup) =>
        Find(schema, "format", lookup) is { ValueKind: JsonValueKind.String } format &&
        format.GetString() is { Length: > 0 } name &&
        !Implied(name, type)
            ? DataType(name) is { } dataType
                ? new Clauses([$"[DataType(DataType.{dataType})]"], [])
                : new Clauses([], [$"Format: {Naming.Xml(name)}."])
            : new Clauses([], []);

    /// <summary>The <c>DataType</c> a format names, for the formats the annotations have a member for.</summary>
    private static string? DataType(string format) => format switch
    {
        "date" => "Date",
        "date-time" => "DateTime",
        "time" => "Time",
        "duration" => "Duration",
        "email" => "EmailAddress",
        "uri" or "url" or "uri-reference" or "iri" => "Url",
        "password" => "Password",
        _ => null,
    };

    /// <summary>True when the C# type the member is written as already spells the format.</summary>
    private static bool Implied(string format, CsType type) => (format, type) switch
    {
        ("int32", CsType.Scalar { Kind: CsType.ScalarKind.Int }) => true,
        ("int64", CsType.Scalar { Kind: CsType.ScalarKind.Long }) => true,
        ("float" or "double", CsType.Scalar { Kind: CsType.ScalarKind.Double }) => true,
        _ => false,
    };

    /// <summary>A numeric position's <c>multipleOf</c> as a remark: no annotation states it.</summary>
    private static IReadOnlyList<string> Multiples(JsonElement schema, Lookup lookup) =>
        Number(schema, "multipleOf", lookup) is { } value && value > 0
            ? [$"A multiple of {Spell(value)}."]
            : [];

    /// <summary>A collection whose items must differ, as a remark: no annotation states it.</summary>
    private static IReadOnlyList<string> Uniqueness(JsonElement schema, CsType type, Lookup lookup) =>
        type is CsType.List && True(schema, "uniqueItems", lookup) ? ["Items are unique."] : [];

    /// <summary>The entry count an object position allows, as the sentences naming it.</summary>
    private static IReadOnlyList<string> Properties(JsonElement schema, Lookup lookup)
    {
        var minimum = Whole(schema, "minProperties", lookup);
        var maximum = Whole(schema, "maxProperties", lookup);
        var remarks = new List<string>(2);
        if (minimum is { } low)
        {
            remarks.Add($"At least {low} properties.");
        }

        if (maximum is { } high)
        {
            remarks.Add($"At most {high} properties.");
        }

        return remarks;
    }

    /// <summary>
    /// An array a <c>prefixItems</c> list types as the sentences naming how many elements it holds.
    /// The positions are the shortest array the document accepts, and <c>items: false</c> makes them
    /// the longest, so the count is a sentence: the member is a record, which no length annotation
    /// fits.
    /// </summary>
    private static IReadOnlyList<string> Arity(JsonElement schema, Lookup lookup)
    {
        if (Find(schema, "prefixItems", lookup) is not { ValueKind: JsonValueKind.Array } prefix ||
            prefix.GetArrayLength() == 0)
        {
            return [];
        }

        var positions = prefix.GetArrayLength();
        var minimum = Whole(schema, "minItems", lookup) ?? 0;
        if (Find(schema, "items", lookup) is { ValueKind: JsonValueKind.False })
        {
            return
            [
                minimum == positions
                    ? $"Exactly {positions} {(positions == 1 ? "element" : "elements")}."
                    : minimum > 0
                        ? $"Between {minimum} and {positions} elements."
                        : $"At most {positions} {(positions == 1 ? "element" : "elements")}.",
            ];
        }

        return minimum > 0 ? [$"At least {minimum} elements."] : [];
    }

    /// <summary>The schema a value must not match, as one sentence quoting it.</summary>
    private static IReadOnlyList<string> Not(JsonElement schema, Lookup lookup) =>
        Find(schema, "not", lookup) is { } excluded
            ? [$"The value must not match {Compact(excluded)}."]
            : [];

    /// <summary>A schema written on one line, so the remark that quotes it stays a sentence.</summary>
    private static string Compact(JsonElement node) =>
        string.Join(" ", node.GetRawText().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// The value of one keyword at a position: the position's own, then the first <c>allOf</c> part
    /// that carries it, then the component a <c>$ref</c> names — the order the direction flags are
    /// read in, so a keyword written beside the reference and one written at the target both reach
    /// the member.
    /// </summary>
    private static JsonElement? Find(JsonElement schema, string keyword, Lookup lookup) =>
        Look(schema, keyword, lookup with { Seen = new HashSet<string>(StringComparer.Ordinal) });

    private static JsonElement? Look(JsonElement schema, string keyword, Lookup lookup)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (schema.TryGetProperty(keyword, out var own))
        {
            return own;
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (Look(part, keyword, lookup) is { } composed)
                {
                    return composed;
                }
            }
        }

        // A reference already entered is not entered twice, so a cycle answers nothing instead of
        // recursing forever.
        return SchemaTypes.Reference(schema) is { } reference &&
            lookup.Seen.Add(reference) &&
            lookup.Source.SchemaOf(reference) is { } target
                ? Look(target.Shape, keyword, lookup)
                : null;
    }

    private static decimal? Number(JsonElement schema, string keyword, Lookup lookup) =>
        Find(schema, keyword, lookup) is { ValueKind: JsonValueKind.Number } value &&
        value.TryGetDecimal(out var number)
            ? number
            : null;

    private static bool True(JsonElement schema, string keyword, Lookup lookup) =>
        Find(schema, keyword, lookup) is { ValueKind: JsonValueKind.True };

    /// <summary>A count the document spells, or null when the keyword is absent or not a non-negative integer.</summary>
    private static int? Whole(JsonElement schema, string keyword, Lookup lookup) =>
        Number(schema, keyword, lookup) is { } value && value >= 0 && value <= int.MaxValue
            ? (int)value
            : null;

    /// <summary>The C# keyword a numeric position is written as, or null when it is not a number.</summary>
    private static string? Numeric(CsType type) => type switch
    {
        CsType.Scalar { Kind: CsType.ScalarKind.Int } => "int",
        CsType.Scalar { Kind: CsType.ScalarKind.Long } => "long",
        CsType.Scalar { Kind: CsType.ScalarKind.Double } => "double",
        _ => null,
    };

    private static string Spell(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The document a reference is resolved in, and the references the walk already entered.</summary>
    private sealed record Lookup(DocumentPlan Source, HashSet<string> Seen);
}