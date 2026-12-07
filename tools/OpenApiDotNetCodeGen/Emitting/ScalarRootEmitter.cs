using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Writes the type a component root that declares no class of its own is carried by, named after
/// the root so the component's own name can be used as a type. A root that lists the texts it
/// allows becomes an enum whose members are those texts; every other root — a scalar, an array, a
/// map or an unconstrained boolean schema — becomes a wrapper that keeps the value the document
/// wrote, so no shape is narrowed and no recursive map has to name itself.
/// </summary>
internal sealed class ScalarRootEmitter
{
    private readonly string _directory;
    private readonly CodeGenSettings _settings;
    private readonly SchemaInfo _root;
    private readonly string _name;

    private ScalarRootEmitter(string directory, CodeGenSettings settings, SchemaInfo root)
    {
        _directory = directory;
        _settings = settings;
        _root = root;
        _name = Naming.Pascal(root.Name);
    }

    /// <summary>
    /// The files one classless root is written as: the enum together with the converter that reads
    /// and writes its wire texts, or the wrapper that carries its own converter. An enum cannot
    /// nest a type, so its converter is a file of its own and every file holds one declaration.
    /// </summary>
    public static IReadOnlyList<GeneratedSource> Emit(
        string directory,
        CodeGenSettings settings,
        SchemaInfo root) =>
        new ScalarRootEmitter(directory, settings, root).Sources();

    private IReadOnlyList<GeneratedSource> Sources() =>
        ScalarRoots.KindOf(_root) is ScalarRootKind.Enumeration
            ? [Enumeration(), Converter()]
            : [Wrapper()];

    /// <summary>
    /// The enum the root's texts become: one member per text, documented with the text the
    /// document writes so a reader can match a value to the wire without leaving the file.
    /// </summary>
    private GeneratedSource Enumeration()
    {
        var writer = CodeWriter.Empty
            .WithLine(Summary(
                $"The <c>{Naming.Xml(_root.Name)}</c> component is the set of texts the document allows at this root."))
            .WithLine($"[JsonConverter(typeof({ConverterName(_name)}))]");

        return Render(writer.WithBlock($"public enum {_name}", Members), _name);
    }

    /// <summary>
    /// The converter that reads and writes an enum root by the texts the document lists, so the
    /// wire never carries the member name and a text the document does not list is refused.
    /// </summary>
    private GeneratedSource Converter()
    {
        var converter = ConverterName(_name);
        var writer = CodeWriter.Empty
            .WithLine($"/// <summary>Reads and writes <see cref=\"{_name}\"/> as the text the document writes.</summary>")
            .WithBlock(
                $"public sealed class {converter} : JsonConverter<{_name}>",
                ConverterMembers);

        return Render(writer, converter);
    }

    /// <summary>
    /// The wrapper every other classless root becomes: the value the document wrote, kept exactly
    /// as it arrived, with the JSON kind beside it and a converter that reads and writes it
    /// unchanged, so an array, a map, a scalar or an unconstrained value keeps its wire form.
    /// </summary>
    private GeneratedSource Wrapper()
    {
        var writer = CodeWriter.Empty
            .WithLine(Summary(
                $"The <c>{Naming.Xml(_root.Name)}</c> component {Shape(_root.Shape)}."))
            .WithLine("/// <remarks>The root declares no member of its own, so the value is kept as the JSON it wrote.</remarks>")
            .WithLine($"[JsonConverter(typeof({_name}.Converter))]");

        return Render(writer.WithBlock($"public sealed class {_name}", Value), _name);
    }

    /// <summary>The members of the enum, each documented with the text it stands for.</summary>
    private CodeWriter Members(CodeWriter body) =>
        Names(_name, ScalarRoots.Values(_root.Shape))
            .Aggregate(
                body,
                (writer, member) => writer
                    .WithLine($"/// <summary>The document writes <c>{Naming.Xml(member.Value)}</c>.</summary>")
                    .WithLine(member.Name + ","));

    /// <summary>
    /// The members of an enum root's converter: the text-to-member switch it reads with and the
    /// member-to-text switch it writes, so neither direction can fall back on the member's name.
    /// </summary>
    private CodeWriter ConverterMembers(CodeWriter body)
    {
        var members = Names(_name, ScalarRoots.Values(_root.Shape)).ToList();
        body = body
            .WithLine("/// <summary>Reads one of the texts the document lists.</summary>")
            .WithLine($"public override {_name} Read(")
            .WithIndent()
            .WithLine("ref Utf8JsonReader reader,")
            .WithLine("Type typeToConvert,")
            .WithLine("JsonSerializerOptions options)")
            .WithOutdent()
            .WithLine("{")
            .WithIndent()
            .WithLine("var text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;")
            .WithLine("return text switch")
            .WithLine("{")
            .WithIndent();
        body = members.Aggregate(
            body,
            (writer, member) => writer.WithLine($"{Quoted(member.Value)} => {_name}.{member.Name},"));
        body = body
            .WithLine($"_ => throw new JsonException($\"{{typeof({_name}).Name}} has no value {{text}}.\"),")
            .WithOutdent()
            .WithLine("};")
            .WithOutdent()
            .WithLine("}")
            .WithLine()
            .WithLine("/// <summary>Writes the text the member stands for.</summary>")
            .WithLine("public override void Write(")
            .WithIndent()
            .WithLine("Utf8JsonWriter writer,")
            .WithLine($"{_name} value,")
            .WithLine("JsonSerializerOptions options) =>")
            .WithIndent()
            .WithLine("writer.WriteStringValue(value switch")
            .WithLine("{")
            .WithIndent();
        body = members.Aggregate(
            body,
            (writer, member) => writer.WithLine($"{_name}.{member.Name} => {Quoted(member.Value)},"));
        return body
            .WithLine($"_ => throw new JsonException($\"{{typeof({_name}).Name}} has no text for the value.\"),")
            .WithOutdent()
            .WithLine("});")
            .WithOutdent()
            .WithOutdent();
    }

    /// <summary>The members a wrapper declares, and the converter that keeps its JSON exactly.</summary>
    private CodeWriter Value(CodeWriter body) =>
        body
            .WithLine("/// <summary>Wraps the value the document writes at a position of this type.</summary>")
            .WithLine($"public {_name}(JsonElement value) => Value = value;")
            .WithLine()
            .WithLine("/// <summary>The value as the document wrote it.</summary>")
            .WithLine("public JsonElement Value { get; }")
            .WithLine()
            .WithLine("/// <summary>The JSON kind the value carries, for a caller that matches on it.</summary>")
            .WithLine("public JsonValueKind Kind => Value.ValueKind;")
            .WithLine()
            .WithLine("/// <summary>The value as the document wrote it.</summary>")
            .WithLine("public override string ToString() => Value.GetRawText();")
            .WithLine()
            .WithLine("/// <summary>Reads and writes the value as the JSON the position wrote.</summary>")
            // The element is read from the document rather than the reflection-based deserializer,
            // so the carrier stays clean under trimming and Native AOT.
            .WithBlock(
                $"public sealed class Converter : JsonConverter<{_name}>",
                converter => converter
                    .WithLine("/// <summary>Reads the JSON the position holds.</summary>")
                    .WithLine($"public override {_name} Read(")
                    .WithIndent()
                    .WithLine("ref Utf8JsonReader reader,")
                    .WithLine("Type typeToConvert,")
                    .WithLine("JsonSerializerOptions options)")
                    .WithOutdent()
                    .WithLine("{")
                    .WithIndent()
                    .WithLine("using var document = JsonDocument.ParseValue(ref reader);")
                    .WithLine($"return new {_name}(document.RootElement.Clone());")
                    .WithOutdent()
                    .WithLine("}")
                    .WithLine()
                    .WithLine("/// <summary>Writes the JSON the value carries.</summary>")
                    .WithLine("public override void Write(")
                    .WithIndent()
                    .WithLine("Utf8JsonWriter writer,")
                    .WithLine($"{_name} value,")
                    .WithLine("JsonSerializerOptions options) =>")
                    .WithIndent()
                    .WithLine("value.Value.WriteTo(writer);")
                    .WithOutdent()
                    .WithOutdent());

    private GeneratedSource Render(CodeWriter writer, string fileName) =>
        GeneratedFile.Render(
            writer,
            Path.Combine(_directory, _settings.FileName(fileName)),
            _settings.ContractsNamespace);

    /// <summary>
    /// The name of the enum's converter. It is a file of its own because C# nests no type inside an
    /// enum, so the converter cannot live beside the enum the way a wrapper's does.
    /// </summary>
    private static string ConverterName(string name) => name + "Converter";

    /// <summary>The root's own prose, or the sentence that stands in when the document writes none.</summary>
    private string Summary(string fallback) =>
        string.IsNullOrWhiteSpace(_root.Description)
            ? $"/// <summary>{fallback}</summary>"
            : $"/// <summary>{Naming.Summary(_root.Description)}</summary>";

    /// <summary>A text as a C# string literal, quote and escape included.</summary>
    private static string Quoted(string value) => $"\"{Naming.Literal(value)}\"";

    /// <summary>
    /// One member per distinct text, named after the text and stepped past a name another text
    /// already took, so two texts that read the same still declare two members.
    /// </summary>
    private static IEnumerable<(string Name, string Value)> Names(
        string name,
        IReadOnlyList<string> values)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal) { name };
        foreach (var value in values)
        {
            var member = Naming.Pascal(value);
            var unique = member;
            for (var step = 2; !taken.Add(unique); step++)
            {
                unique = member + step;
            }

            yield return (unique, value);
        }
    }

    /// <summary>The shape a wrapper carries, as the predicate that documents it.</summary>
    private static string Shape(JsonElement shape) =>
        shape.ValueKind != JsonValueKind.Object
            ? "is a value the document leaves unconstrained"
            : SchemaTypes.Name(shape) switch
            {
                "array" => "is an array the document declares at this root",
                "object" => "is a map whose keys the document does not name",
                "string" => "is a text the document declares at this root",
                "boolean" => "is a flag the document declares at this root",
                "integer" => "is a whole number the document declares at this root",
                "number" => "is a number the document declares at this root",
                _ => "is a value with no declared type",
            };
}