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
                .. Contains(schema, type, lookup),
                .. Keys(schema, type, lookup),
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
        // A base64 text is written as the bytes it decodes to, so `format: byte` restates nothing.
        ("byte", CsType.Scalar { Kind: CsType.ScalarKind.Bytes }) => true,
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
    /// The positions are the shortest array the document accepts, and <c>items: false</c> — or the
    /// 2020-12 <c>unevaluatedItems: false</c> — makes them the longest, so the count is a sentence:
    /// the member is a record, which no length annotation fits.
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
        if (Find(schema, "items", lookup) is { ValueKind: JsonValueKind.False } ||
            Find(schema, "unevaluatedItems", lookup) is { ValueKind: JsonValueKind.False })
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

    /// <summary>
    /// A <c>contains</c> rule as one sentence on the array, counting the elements that must match
    /// it. <c>contains</c> alone demands one, <c>minContains</c> raises or — at zero — lifts that
    /// demand, and <c>maxContains</c> caps how many elements may match the schema it names.
    /// </summary>
    private static IReadOnlyList<string> Contains(JsonElement schema, CsType type, Lookup lookup)
    {
        if (type is not CsType.List || Find(schema, "contains", lookup) is not { } rule)
        {
            return [];
        }

        var minimum = Whole(schema, "minContains", lookup) ?? 1;
        var maximum = Whole(schema, "maxContains", lookup);
        var match = $"match {Compact(rule)}";
        return (minimum, maximum) switch
        {
            (0, null) => [],
            (0, { } most) => [$"At most {Elements(most)} may {match}."],
            ({ } least, { } most) when least == most => [$"Exactly {Elements(least)} must {match}."],
            ({ } least, { } most) => [$"Between {least} and {most} elements must {match}."],
            _ => [$"At least {Elements(minimum)} must {match}."],
        };
    }

    private static string Elements(int count) => $"{count} {(count == 1 ? "element" : "elements")}";

    /// <summary>
    /// What a map's keys must be: the rule its <c>propertyNames</c> schema states, and the patterns
    /// a closed pattern-keyed map leaves as its only accepted keys. A class names every member, so
    /// only a map — whose keys the document never writes — carries a key rule.
    /// </summary>
    private static IReadOnlyList<string> Keys(JsonElement schema, CsType type, Lookup lookup)
    {
        if (type is not CsType.Map)
        {
            return [];
        }

        return
        [
            .. KeyRule(Find(schema, "propertyNames", lookup), lookup),
            .. KeyPatterns(schema, lookup),
        ];
    }

    /// <summary>
    /// A <c>propertyNames</c> schema as one sentence, or as a quote when it carries a keyword the
    /// sentence cannot spell. A schema of <c>false</c> refuses every key.
    /// </summary>
    private static IReadOnlyList<string> KeyRule(JsonElement? schema, Lookup lookup)
    {
        if (schema is not { } names || names.ValueKind == JsonValueKind.True)
        {
            return [];
        }

        if (names.ValueKind == JsonValueKind.False)
        {
            return ["The object has no keys."];
        }

        return names.ValueKind == JsonValueKind.Object && KeyClauses(names, lookup) is { Count: > 0 } clauses
            ? [$"Every key {string.Join(" and ", clauses)}."]
            : [$"Every key matches {Compact(names)}."];
    }

    /// <summary>The predicates a key schema states, or none when one of its keywords has no predicate.</summary>
    private static IReadOnlyList<string> KeyClauses(JsonElement names, Lookup lookup)
    {
        if (names.EnumerateObject().Any(static entry =>
                entry.Name is not ("pattern" or "minLength" or "maxLength" or "enum" or "const")))
        {
            return [];
        }

        var clauses = new List<string>(4);
        if (names.TryGetProperty("pattern", out var pattern) &&
            pattern.ValueKind == JsonValueKind.String &&
            pattern.GetString() is { Length: > 0 } regex)
        {
            clauses.Add($"matches the regular expression {regex}");
        }

        var minimum = Whole(names, "minLength", lookup);
        var maximum = Whole(names, "maxLength", lookup);
        switch (minimum, maximum)
        {
            case ({ } low, { } high) when low == high:
                clauses.Add($"is exactly {Characters(low)}");
                break;
            case ({ } low, { } high):
                clauses.Add($"is between {low} and {Characters(high)}");
                break;
            case ({ } low, null):
                clauses.Add($"is at least {Characters(low)}");
                break;
            case (null, { } high):
                clauses.Add($"is at most {Characters(high)}");
                break;
        }

        if (names.TryGetProperty("enum", out var values) &&
            values.ValueKind == JsonValueKind.Array &&
            values.GetArrayLength() > 0)
        {
            clauses.Add($"is one of {string.Join(", ", values.EnumerateArray().Select(static item => item.GetRawText()))}");
        }

        if (names.TryGetProperty("const", out var pinned))
        {
            clauses.Add($"is {pinned.GetRawText()}");
        }

        return clauses;
    }

    private static string Characters(int count) => $"{count} {(count == 1 ? "character" : "characters")}";

    /// <summary>
    /// A pattern-keyed map the document closes: with no <c>additionalProperties</c> beside the
    /// patterns, <c>unevaluatedProperties: false</c> leaves a matching key the only one accepted.
    /// </summary>
    private static IReadOnlyList<string> KeyPatterns(JsonElement schema, Lookup lookup) =>
        Find(schema, "unevaluatedProperties", lookup) is { ValueKind: JsonValueKind.False } &&
        Find(schema, "patternProperties", lookup) is { ValueKind: JsonValueKind.Object } &&
        Find(schema, "additionalProperties", lookup) is null
            ? ["Only a key matching a declared pattern is accepted."]
            : [];

    /// <summary>The schema a value must not match, as one sentence quoting it.</summary>
    private static IReadOnlyList<string> Not(JsonElement schema, Lookup lookup) =>
        Find(schema, "not", lookup) is { } excluded
            ? [$"The value must not match {Compact(excluded)}."]
            : [];

    /// <summary>
    /// The sentences a position's conditional applicators state about the object it types. A branch
    /// that requires a field cannot make it <c>required</c> in C# — the branch may not apply — so
    /// the requirement is recorded on the class instead of being dropped, beside the invariants
    /// <c>dependentRequired</c> and a dependent schema's own <c>required</c> list state.
    /// </summary>
    internal static IReadOnlyList<string> Invariants(JsonElement schema, DocumentPlan source)
    {
        var lookup = new Lookup(source, new HashSet<string>(StringComparer.Ordinal));
        return
        [
            .. Branches(schema, lookup),
            .. Dependencies(schema, lookup),
        ];
    }

    /// <summary>
    /// The sentence an <c>if</c>/<c>then</c>/<c>else</c> trio states: which fields the branch that
    /// applies requires, read against the condition that selects it.
    /// </summary>
    private static IReadOnlyList<string> Branches(JsonElement schema, Lookup lookup)
    {
        if (Find(schema, "if", lookup) is not { } condition)
        {
            return [];
        }

        var when = $"when {When(condition, lookup)}";
        return
        [
            .. Branch(Find(schema, "then", lookup), (when, Otherwise: false), lookup),
            .. Branch(Find(schema, "else", lookup), ("otherwise", Otherwise: true), lookup),
        ];
    }

    /// <summary>
    /// What one branch requires. A <c>false</c> branch accepts nothing, so it says the condition
    /// must (not) hold rather than quoting an impossible object; a branch that requires no field
    /// keeps the schema it applies as a quote, so the keyword is never dropped.
    /// </summary>
    private static IReadOnlyList<string> Branch(
        JsonElement? branch,
        (string When, bool Otherwise) at,
        Lookup lookup)
    {
        if (branch is not { } schema || schema.ValueKind == JsonValueKind.True)
        {
            return [];
        }

        if (schema.ValueKind == JsonValueKind.False)
        {
            return [at.Otherwise ? "The condition must hold." : "The condition must not hold."];
        }

        var names = NamesAt(schema, "required", lookup);
        if (names.Count > 0)
        {
            return [$"{Required(names)} {at.When}."];
        }

        return schema.ValueKind == JsonValueKind.Object && schema.EnumerateObject().Any()
            ? [$"The object must match {Compact(schema)} {at.When}."]
            : [];
    }

    /// <summary>
    /// The invariants a <c>dependentRequired</c> map and a <c>dependentSchemas</c> map state: a
    /// field the object requires once another field is present.
    /// </summary>
    private static IReadOnlyList<string> Dependencies(JsonElement schema, Lookup lookup)
    {
        var named = Find(schema, "dependentRequired", lookup) is { ValueKind: JsonValueKind.Object } dependencies
            ? dependencies.EnumerateObject()
                .Select(entry => Names(entry.Value) is { Count: > 0 } fields
                    ? $"{Required(fields)} when <c>{Naming.Xml(entry.Name)}</c> is present."
                    : null)
                .OfType<string>()
                .ToList()
            : [];
        var dependents = Find(schema, "dependentSchemas", lookup) is { ValueKind: JsonValueKind.Object } schemas
            ? schemas.EnumerateObject()
                .Select(entry => Dependent(entry.Name, entry.Value, lookup))
                .ToList()
            : [];
        return [.. named, .. dependents];
    }

    /// <summary>
    /// What one dependent schema requires, named by the field that triggers it; a schema that
    /// requires nothing keeps itself as a quote.
    /// </summary>
    private static string Dependent(string name, JsonElement schema, Lookup lookup)
    {
        var names = NamesAt(schema, "required", lookup);
        return names.Count > 0
            ? $"{Required(names)} when <c>{Naming.Xml(name)}</c> is present."
            : $"When <c>{Naming.Xml(name)}</c> is present the object must match {Compact(schema)}.";
    }

    /// <summary>
    /// A condition as the fields it names and the values it pins, when that is all it says. Any
    /// other keyword stays a quoted schema, because prose would otherwise describe only half the
    /// condition that selects a branch.
    /// </summary>
    private static string When(JsonElement condition, Lookup lookup) =>
        Describe(condition, lookup) is { Count: > 0 } clauses
            ? string.Join(" and ", clauses)
            : $"the object matches {Compact(condition)}";

    private static IReadOnlyList<string> Describe(JsonElement condition, Lookup lookup)
    {
        if (condition.ValueKind != JsonValueKind.Object ||
            condition.EnumerateObject().Any(static entry => entry.Name is not ("required" or "properties")))
        {
            return [];
        }

        var declared = Find(condition, "properties", lookup);
        if (declared is { } present && present.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        var pinned = declared is { } map
            ? map.EnumerateObject()
                .Select(entry => (entry.Name, Value: Pinned(entry.Value, lookup)))
                .ToList()
            : [];
        if (pinned.Any(static entry => entry.Value is null))
        {
            return [];
        }

        var pinnedNames = pinned.Select(static entry => entry.Name).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. NamesAt(condition, "required", lookup)
                .Where(name => !pinnedNames.Contains(name))
                .Select(static name => $"<c>{Naming.Xml(name)}</c> is present"),
            .. pinned.Select(static entry => $"<c>{Naming.Xml(entry.Name)}</c> is <c>{Naming.Xml(entry.Value)}</c>"),
        ];
    }

    /// <summary>The value one condition pins, as the text a sentence quotes, or null when it pins none.</summary>
    private static string? Pinned(JsonElement schema, Lookup lookup)
    {
        if (Find(schema, "const", lookup) is { } value)
        {
            return Compact(value);
        }

        return Find(schema, "enum", lookup) is { ValueKind: JsonValueKind.Array } values &&
            values.GetArrayLength() == 1
                ? Compact(values[0])
                : null;
    }

    /// <summary>The field names a <c>required</c>-shaped array holds.</summary>
    private static IReadOnlyList<string> NamesAt(JsonElement schema, string keyword, Lookup lookup) =>
        Find(schema, keyword, lookup) is { ValueKind: JsonValueKind.Array } array
            ? Names(array)
            : [];

    private static IReadOnlyList<string> Names(JsonElement array) =>
        array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray()
                .Where(static item => item.ValueKind == JsonValueKind.String)
                .Select(static item => item.GetString()!)
                .ToList()
            : [];

    /// <summary>"The <c>a</c> field is required", or the plural form of a list.</summary>
    private static string Required(IReadOnlyList<string> names) =>
        $"{Fields(names)} {(names.Count == 1 ? "is" : "are")} required";

    private static string Fields(IReadOnlyList<string> names) =>
        names.Count == 1
            ? $"The <c>{Naming.Xml(names[0])}</c> field"
            : $"The {string.Join(", ", names.Take(names.Count - 1).Select(static name => $"<c>{Naming.Xml(name)}</c>"))} and <c>{Naming.Xml(names[^1])}</c> fields";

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