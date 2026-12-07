using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The <c>application/problem+json</c> failure body an operation's responses declare. It is read
/// apart from the selected response, because the schema usually sits on a 4xx or 5xx the method
/// does not answer with, and the runtime still reads that body when the server fails.
/// </summary>
internal sealed record ProblemInfo
{
    /// <summary>The schema the document writes for the problem body.</summary>
    public required JsonElement Schema { get; init; }

    /// <summary>
    /// The JSON pointer that reaches <see cref="Schema"/>, so a <c>$defs</c> container beside it
    /// is registered under the pointer the document writes to reach it.
    /// </summary>
    public string? SchemaPointer { get; init; }

    /// <summary>
    /// The C# model an inline problem object became, or <see langword="null"/> when the schema is a
    /// reference: the component it names is already a model of its own.
    /// </summary>
    public string? Model { get; init; }

    public bool Equals(ProblemInfo? other) =>
        other is not null &&
        SchemaPointer == other.SchemaPointer &&
        Model == other.Model &&
        NodeEquality.SameSchema(Schema, other.Schema);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            SchemaPointer?.GetHashCode() ?? 0,
            NodeEquality.Combine(Model?.GetHashCode() ?? 0, NodeEquality.HashSchema(Schema)));
}