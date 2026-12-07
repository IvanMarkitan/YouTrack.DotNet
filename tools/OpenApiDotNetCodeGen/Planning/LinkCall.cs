namespace OpenApiDotNetCodeGen;

/// <summary>
/// The arguments a link's follow-up reads for itself, settled by <see cref="OperationPlan.Linked"/>:
/// the envelope type of the response the link was declared on, the C# local each supplied parameter
/// is read into, and the link parameters no rule could satisfy, which the remark names and the
/// signature leaves to the caller.
/// </summary>
internal sealed record LinkCall(
    string ResponseType,
    IReadOnlyList<LinkArgument> Arguments,
    IReadOnlyList<LinkParameterInfo> Unread,
    IReadOnlyDictionary<ParameterInfo, string> Locals)
{
    /// <summary>True when the follow-up reads this parameter for itself instead of taking it.</summary>
    public bool Binds(ParameterInfo parameter) => Locals.ContainsKey(parameter);
}