namespace OpenApiDotNetCodeGen;

/// <summary>
/// One same-document link and the call that follows it: the operation whose response declares the
/// link, the link itself, the operation it points at, and the method the client makes for it.
/// </summary>
internal sealed record LinkFollowUp(
    OperationInfo Source,
    LinkInfo Link,
    OperationInfo Target,
    string MethodName);