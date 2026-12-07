namespace OpenApiDotNetCodeGen;

/// <summary>
/// One argument a link supplies to the follow-up call, settled before emission: the target
/// operation's parameter and the C# expression its value is read from — the declaring response for a
/// <c>$response.body#/…</c> expression, or the text itself for a literal the document writes.
/// </summary>
internal sealed record LinkArgument(ParameterInfo Parameter, string Expression);