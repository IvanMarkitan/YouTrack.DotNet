namespace OpenApiDotNetCodeGen;

/// <summary>
/// One same-document link and the call that follows it: the operation whose response declares the
/// link, the link itself, the operation it points at, the method the client makes for it, and the
/// arguments the link supplies — the ones the response carries, and the ones it could not read and
/// leaves to the caller.
/// </summary>
internal sealed record LinkFollowUp(
    OperationInfo Source,
    LinkInfo Link,
    OperationInfo Target,
    string MethodName,
    IReadOnlyList<LinkArgument> Arguments,
    IReadOnlyList<LinkParameterInfo> Unread);