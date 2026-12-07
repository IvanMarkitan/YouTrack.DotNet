using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The fields an <c>application/x-www-form-urlencoded</c> body's <c>encoding</c> map says more
/// about than the form serialization assumes: the ones that name a <c>style</c>, turn
/// <c>explode</c> off or on, or keep the reserved characters literal.
/// </summary>
internal static class FormFieldPlan
{
    /// <summary>
    /// The encoding entries a form body names, in document order, each carrying the keywords the
    /// entry actually writes. An entry that writes none of them is left out, so a document with no
    /// <c>encoding</c> emits the form the way every form was emitted before.
    /// </summary>
    public static IReadOnlyList<FormField> Read(BodyInfo body) =>
        body.Encoding.ValueKind != JsonValueKind.Object
            ? []
            : body.Encoding
                .EnumerateObject()
                .Select(entry => Field(entry.Name, entry.Value))
                .OfType<FormField>()
                .ToList();

    /// <summary>
    /// The field an encoding entry describes, or <see langword="null"/> when it writes none of the
    /// keywords the form serialization already answers by itself. A <c>style</c> it does not name
    /// stays <c>form</c>, which is the default.
    /// </summary>
    private static FormField? Field(string name, JsonElement entry)
    {
        var style = Text(entry, "style");
        var explode = Flag(entry, "explode");
        var allowReserved = Flag(entry, "allowReserved") is true;
        return style is null && explode is null && !allowReserved
            ? null
            : new FormField(name)
            {
                Style = style ?? "form",
                Explode = explode,
                AllowReserved = allowReserved,
            };
    }

    private static string? Text(JsonElement entry, string keyword) =>
        entry.TryGetProperty(keyword, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool? Flag(JsonElement entry, string keyword) =>
        entry.TryGetProperty(keyword, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            }
            : null;
}