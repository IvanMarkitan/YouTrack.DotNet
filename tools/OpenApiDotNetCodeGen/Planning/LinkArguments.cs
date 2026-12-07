using System.Globalization;
using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Reads what a link hands its follow-up call from the document: the parameters whose value the
/// response the link was declared on already carries, and the literals the document writes out. A
/// value no rule here can turn into C# stays the caller's, so the follow-up still compiles and the
/// remark says which parameter the link meant and why it could not take it.
/// </summary>
internal sealed class LinkArguments
{
    /// <summary>The prefix a runtime expression that names a part of the response body takes.</summary>
    private const string BodyPrefix = "$response.body#";

    private readonly DocumentPlan _document;
    private readonly OperationInfo _source;

    /// <summary>Reads links declared by one operation's response against the document that types them.</summary>
    internal LinkArguments(DocumentPlan document, OperationInfo source)
    {
        _document = document;
        _source = source;
    }

    /// <summary>
    /// The link's parameters, split into the ones the follow-up reads for itself and the ones it
    /// leaves to the caller. A parameter the target does not declare, an expression naming anything
    /// but the response body, and a value of another type all keep the caller's argument.
    /// </summary>
    internal (IReadOnlyList<LinkArgument> Arguments, IReadOnlyList<LinkParameterInfo> Unread) Read(
        LinkInfo link,
        OperationInfo target)
    {
        var declared = Declared(target);
        var resolved = link.Parameters
            .Select(supplied => (
                Supplied: supplied,
                Parameter: declared.FirstOrDefault(candidate =>
                    string.Equals(candidate.Name, supplied.Name, StringComparison.Ordinal))))
            .Select(item => (
                item.Supplied,
                item.Parameter,
                Value: item.Parameter is { } parameter ? Expression(parameter, item.Supplied.Value) : null))
            .ToList();

        return (
            resolved
                .Where(static item => item.Value is not null)
                .Select(static item => new LinkArgument(item.Parameter!, item.Value!))
                .ToList(),
            resolved
                .Where(static item => item.Value is null)
                .Select(static item => item.Supplied)
                .ToList());
    }

    /// <summary>
    /// The parameters the follow-up's signature carries that a link can fill: every one but a query
    /// or header parameter the operation grouped into the record it takes instead.
    /// </summary>
    private static IReadOnlyList<ParameterInfo> Declared(OperationInfo target)
    {
        var grouped = ParameterGroup.Applies(target);
        return target.PathParameters
            .Concat(grouped ? Enumerable.Empty<ParameterInfo>() : target.QueryParameters)
            .Concat(grouped ? Enumerable.Empty<ParameterInfo>() : target.HeaderParameters)
            .Concat(target.CookieParameters)
            .ToList();
    }

    /// <summary>
    /// The C# expression one link value becomes for a parameter, or <see langword="null"/> when the
    /// generated code cannot evaluate it.
    /// </summary>
    private string? Expression(ParameterInfo parameter, string value)
    {
        if (!value.StartsWith('$'))
        {
            return Literal(parameter, value);
        }

        return value.StartsWith(BodyPrefix, StringComparison.Ordinal)
            ? Pointer(parameter, value[BodyPrefix.Length..])
            : null;
    }

    /// <summary>The C# expression a literal the document writes becomes, or null when the type has none.</summary>
    private static string? Literal(ParameterInfo parameter, string value) =>
        QueryTyping.KindOf(parameter) switch
        {
            QueryKind.String => $"\"{Naming.Literal(value)}\"",
            QueryKind.Integer when int.TryParse(
                value,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out var number) => number.ToString(CultureInfo.InvariantCulture),
            QueryKind.Long when long.TryParse(
                value,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out var wide) => $"{wide.ToString(CultureInfo.InvariantCulture)}L",
            QueryKind.Boolean when bool.TryParse(value, out var flag) => flag ? "true" : "false",
            _ => null,
        };

    /// <summary>
    /// The C# expression a <c>$response.body#/…</c> pointer becomes: the declaring response's body
    /// walked segment by segment — an array index, then a member — and checked against the type the
    /// parameter takes. A pointer the response's schema cannot resolve, or one that reaches a value
    /// the parameter cannot hold, answers null.
    /// </summary>
    private string? Pointer(ParameterInfo parameter, string pointer)
    {
        if (_source.Response.Schema is not { ValueKind: JsonValueKind.Object } schema ||
            pointer.Length == 0 ||
            pointer[0] != '/')
        {
            return null;
        }

        var segments = pointer.Split('/').Skip(1).Select(Unescape).ToList();
        if (segments.Any(static segment => segment.Length == 0))
        {
            return null;
        }

        var expression = "response.Data";
        var current = schema;
        var model = Model(schema) ??
            (_source.Response.Model is { Length: > 0 } inline
                ? _document.ByName.GetValueOrDefault(inline)
                : null);
        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            var last = index == segments.Count - 1;
            if (model is null)
            {
                if (last ||
                    !int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out _) ||
                    Items(current) is not { } items)
                {
                    return null;
                }

                expression += $"[{segment}]";
                current = items;
                model = Model(items);
                continue;
            }

            if (Property(model, segment) is not { } property)
            {
                return null;
            }

            if (last)
            {
                return ModelMembers.Name(model, property.JsonName, _document) is { } end
                    ? Value(expression + "." + end, property, parameter)
                    : null;
            }

            if (SchemaTypes.Reference(property.Schema) is not null ||
                ModelMembers.Name(model, property.JsonName, _document) is not { } member)
            {
                return null;
            }

            expression += "." + member;
            current = property.Schema;
            model = property.Model is { Length: > 0 } next ? _document.ByName.GetValueOrDefault(next) : null;
        }

        return null;
    }

    /// <summary>
    /// The member a segment names on a class: its JSON name, and only when the response shape writes
    /// it — a write-only member is not part of the value the response carries.
    /// </summary>
    private static PropertyInfo? Property(SchemaInfo model, string segment) =>
        model.Properties.FirstOrDefault(property =>
            string.Equals(property.JsonName, segment, StringComparison.Ordinal) &&
            ModelShapes.Keeps(property, WireSide.Response));

    /// <summary>
    /// The C# expression a pointer's final member becomes for the parameter, or null when the two
    /// types disagree or the value may be missing where the parameter requires one.
    /// </summary>
    private static string? Value(string expression, PropertyInfo property, ParameterInfo parameter)
    {
        var kind = ScalarKind(property.Schema);
        if (kind is not { } scalar || scalar != QueryTyping.KindOf(parameter))
        {
            return null;
        }

        if (scalar is QueryKind.Boolean or QueryKind.Integer or QueryKind.Long)
        {
            // A nullable value type cannot reach a parameter declared without a `?`, and taking the
            // missing value for zero would send a request the document never described.
            return !property.Required || property.Nullable ? null : expression;
        }

        // A reference type may be null where the response left it out; the parameter the follow-up
        // takes is the one the document marked required, so the value is passed as it is read.
        return expression + "!";
    }

    /// <summary>The scalar kind a member's inline schema names, or null for anything else.</summary>
    private static QueryKind? ScalarKind(JsonElement schema) =>
        SchemaTypes.Name(schema) switch
        {
            "boolean" or "integer" or "string" => QueryTyping.KindOf(schema),
            _ => null,
        };

    private SchemaInfo? Model(JsonElement schema) =>
        SchemaTypes.Reference(schema) is { } reference ? _document.SchemaOf(reference) : null;

    private static JsonElement? Items(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("items", out var items) &&
        items.ValueKind == JsonValueKind.Object
            ? items
            : null;

    /// <summary>A JSON pointer segment as the name it selects: <c>~1</c> is a slash and <c>~0</c> a tilde.</summary>
    private static string Unescape(string segment) =>
        segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
}