namespace OpenApiDotNetCodeGen;

/// <summary>
/// Writes the type a union with no discriminated base is carried by. The JSON a position wrote is
/// kept exactly as it arrived, and each member says whether the value holds one shape and reads it
/// when it does, so a caller narrows the value instead of casting raw JSON and writes it back
/// unchanged.
/// </summary>
internal static class UnionValueEmitter
{
    public static GeneratedSource Emit(string directory, CodeGenSettings settings, string name)
    {
        var writer = CodeWriter.Empty
            .WithLine("/// <summary>")
            .WithLine("/// A value the document lets be more than one shape, with no discriminated")
            .WithLine("/// base to say which: each member names a shape the value may hold.")
            .WithLine("/// </summary>")
            .WithLine($"[JsonConverter(typeof({name}.Converter))]");

        writer = writer.WithBlock(
            $"public sealed class {name}",
            body => Members(body, name));

        return GeneratedFile.Render(
            writer,
            Path.Combine(directory, settings.FileName(name)),
            settings.ContractsNamespace);
    }

    private static CodeWriter Members(CodeWriter body, string name) =>
        body
            .WithLine("/// <summary>Wraps the JSON a union position holds.</summary>")
            .WithLine($"public {name}(JsonElement value) => Value = value;")
            .WithLine()
            .WithLine("/// <summary>The value as the document wrote it.</summary>")
            .WithLine("public JsonElement Value { get; }")
            .WithLine()
            .WithLine("/// <summary>The JSON kind the value carries, for a caller that matches on it.</summary>")
            .WithLine("public JsonValueKind Kind => Value.ValueKind;")
            .WithLine()
            .WithLine("/// <summary>True when the value holds text.</summary>")
            .WithLine("public bool IsString => Kind == JsonValueKind.String;")
            .WithLine()
            .WithLine("/// <summary>True when the value holds an object.</summary>")
            .WithLine("public bool IsObject => Kind == JsonValueKind.Object;")
            .WithLine()
            .WithLine("/// <summary>True when the value holds an array.</summary>")
            .WithLine("public bool IsArray => Kind == JsonValueKind.Array;")
            .WithLine()
            .WithLine("/// <summary>True when the value holds a number.</summary>")
            .WithLine("public bool IsNumber => Kind == JsonValueKind.Number;")
            .WithLine()
            .WithLine("/// <summary>True when the value holds a flag.</summary>")
            .WithLine("public bool IsBoolean => Kind is JsonValueKind.True or JsonValueKind.False;")
            .WithLine()
            .WithLine("/// <summary>The text the value holds, or <see langword=\"null\"/> when it holds another shape.</summary>")
            .WithLine("public string? AsString() => IsString ? Value.GetString() : null;")
            .WithLine()
            .WithLine("/// <summary>The object the value holds, or <see langword=\"null\"/> when it holds another shape.</summary>")
            .WithLine("public JsonElement? AsObject() => IsObject ? Value : null;")
            .WithLine()
            .WithLine("/// <summary>The entries the value holds, or <see langword=\"null\"/> when it holds another shape.</summary>")
            .WithLine("public IReadOnlyList<JsonElement>? AsArray() =>")
            .WithIndent()
            .WithLine("IsArray ? [.. Value.EnumerateArray().Select(static entry => entry.Clone())] : null;")
            .WithOutdent()
            .WithLine()
            .WithLine("/// <summary>The number the value holds, or <see langword=\"null\"/> when it holds another shape.</summary>")
            .WithLine("public double? AsNumber() => IsNumber && Value.TryGetDouble(out var number) ? number : null;")
            .WithLine()
            .WithLine("/// <summary>The flag the value holds, or <see langword=\"null\"/> when it holds another shape.</summary>")
            .WithLine("public bool? AsBoolean() => Kind switch")
            .WithLine("{")
            .WithIndent()
            .WithLine("JsonValueKind.True => true,")
            .WithLine("JsonValueKind.False => false,")
            .WithLine("_ => null,")
            .WithOutdent()
            .WithLine("};")
            .WithLine()
            .WithLine("/// <summary>The value as the document wrote it.</summary>")
            .WithLine("public override string ToString() => Value.GetRawText();")
            .WithLine()
            .WithLine("/// <summary>Reads and writes the value as the JSON the position wrote.</summary>")
            // The element is read from the document rather than the reflection-based deserializer,
            // so the carrier stays clean under trimming and Native AOT.
            .WithBlock(
                $"public sealed class Converter : JsonConverter<{name}>",
                converter => converter
                    .WithLine("/// <summary>Reads the JSON the position holds.</summary>")
                    .WithLine($"public override {name} Read(")
                    .WithIndent()
                    .WithLine("ref Utf8JsonReader reader,")
                    .WithLine("Type typeToConvert,")
                    .WithLine("JsonSerializerOptions options)")
                    .WithOutdent()
                    .WithLine("{")
                    .WithIndent()
                    .WithLine("using var document = JsonDocument.ParseValue(ref reader);")
                    .WithLine($"return new {name}(document.RootElement.Clone());")
                    .WithOutdent()
                    .WithLine("}")
                    .WithLine()
                    .WithLine("/// <summary>Writes the JSON the value carries.</summary>")
                    .WithLine("public override void Write(")
                    .WithIndent()
                    .WithLine("Utf8JsonWriter writer,")
                    .WithLine($"{name} value,")
                    .WithLine("JsonSerializerOptions options) =>")
                    .WithIndent()
                    .WithLine("value.Value.WriteTo(writer);")
                    .WithOutdent()
                    .WithOutdent());
}