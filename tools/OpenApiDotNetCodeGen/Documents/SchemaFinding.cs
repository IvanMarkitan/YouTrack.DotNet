namespace OpenApiDotNetCodeGen;

/// <summary>One place where a document stops matching the official OpenAPI JSON Schema.</summary>
public sealed record SchemaFinding(string Location, string Message);