using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The values one operation plan is built from: the operation and the name its method carries, the
/// three answers a schema asks for — a component's type name, a union's, and the typer that decides
/// both — and the settings, hoisted default names and grouped-parameter record the run decided.
/// Grouping them keeps the factory one argument wide, so a caller names the value it supplies.
/// </summary>
/// <param name="Operation">The operation the plan describes.</param>
/// <param name="MethodName">The method the operation is emitted as, without the transport tail.</param>
/// <param name="TypeName">The C# type a component reference names, or <see langword="null"/> for none.</param>
/// <param name="UnionType">The C# type a union schema names, or <see langword="null"/> for none.</param>
/// <param name="Typer">The typer that decides every other schema's C# type.</param>
/// <param name="Settings">The settings the run decided, or <see langword="null"/> for the defaults.</param>
/// <param name="DefaultNames">The constant each hoisted long default is named by, or <see langword="null"/> for none.</param>
/// <param name="ParametersType">The record the query and header parameters are carried in, or <see langword="null"/> when each is an argument of its own.</param>
/// <param name="ResponseHeadersType">The record the selected response's declared headers are read as, or <see langword="null"/> when it declares none.</param>
internal sealed record OperationPlanRequest(
    OperationInfo Operation,
    string MethodName,
    Func<string, string?> TypeName,
    Func<JsonElement, string?> UnionType,
    SchemaTyper Typer,
    CodeGenSettings? Settings = null,
    IReadOnlyDictionary<ParameterInfo, string>? DefaultNames = null,
    string? ParametersType = null,
    string? ResponseHeadersType = null);