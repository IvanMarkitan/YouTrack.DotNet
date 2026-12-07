namespace OpenApiDotNetCodeGen;

/// <summary>
/// One operation's callbacks, ready to emit: the plan the payload types are read from, the folder
/// the record lands in, the method name each callback class is named after, and the settings that
/// decide the file name and namespace.
/// </summary>
internal sealed record CallbackRoutesRequest(
    DocumentPlan Source,
    string Directory,
    IReadOnlyDictionary<OperationInfo, string> Names,
    CodeGenSettings Settings);