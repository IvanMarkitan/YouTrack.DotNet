namespace OpenApiDotNetCodeGen;

/// <summary>
/// The values one response-headers record is rendered from: the document whose operations declare
/// them, the folder its model tree is staged in, the method name each operation took, and the names
/// the run decided. Grouping them keeps the emitter one argument wide, so a caller names the value
/// it supplies.
/// </summary>
/// <param name="Source">The document whose operations the record is written for.</param>
/// <param name="Directory">The folder the model tree is staged in.</param>
/// <param name="Names">The method name each operation took.</param>
/// <param name="Settings">The names the run decided.</param>
internal sealed record ResponseHeadersRequest(
    DocumentPlan Source,
    string Directory,
    IReadOnlyDictionary<OperationInfo, string> Names,
    CodeGenSettings Settings);