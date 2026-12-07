namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits the <c>JsonSerializerContext</c> a generated client resolves its serializer metadata
/// from: one <c>JsonSerializable</c> per type the transport reads or writes, so the metadata comes
/// from generated code rather than reflection.
/// </summary>
internal static class JsonContextEmitter
{
    /// <summary>
    /// Types the transport never hands to the serializer: a binary response is read as bytes and a
    /// stream is posted as content, so neither has JSON metadata to generate.
    /// </summary>
    private static readonly string[] Unserialized = ["Stream", "byte[]"];

    /// <summary>
    /// Renders the context for <paramref name="types"/> into the shared folder of the emitted tree.
    /// Each type is registered as given and as a list of itself, because a response the document
    /// declares as an array is read back as <c>List&lt;T&gt;</c>. The description is sorted, so the
    /// same document renders the same file.
    /// </summary>
    public static GeneratedSource Emit(
        string directory,
        CodeGenSettings settings,
        IEnumerable<string> types)
    {
        var registered = types
            .Where(static type => !Unserialized.Contains(type, StringComparer.Ordinal))
            .SelectMany(static type => type.StartsWith("List<", StringComparison.Ordinal)
                ? new[] { type }
                : [type, "List<" + type + ">"])
            .Append("JsonElement")
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static type => type, StringComparer.Ordinal);

        var writer = CodeWriter.Empty
            .WithLine("/// <summary>")
            .WithLine("/// The serializer metadata for every type the generated client reads or writes, so")
            .WithLine("/// System.Text.Json builds it from generated code instead of reflection.")
            .WithLine("/// </summary>");
        foreach (var type in registered)
        {
            writer = writer.WithLine($"[JsonSerializable(typeof({type}))]");
        }

        writer = writer.WithLine(
            $"internal partial class {settings.ServiceName}JsonContext : JsonSerializerContext;");

        return GeneratedFile.Render(
            writer,
            Path.Combine(directory, TreeFolders.Shared, settings.FileName(settings.ServiceName + "JsonContext")),
            settings.Namespace,
            contractsImport: settings.ContractsImport);
    }
}