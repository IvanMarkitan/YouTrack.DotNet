using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Turns the document's schemas into one file each. It keeps nothing between calls: the plan, the
/// typer, the model plan and the settings arrive as arguments, and the warnings it produces come
/// back with the files rather than being appended to a list it was handed.
/// </summary>
internal static class ModelEmitter
{
    public static (IReadOnlyList<GeneratedSource> Sources, IReadOnlyList<string> Warnings) Emit(
        DocumentPlan source,
        string directory,
        ModelPlan plan,
        CodeGenSettings settings)
    {
        var context = new Context(source, new SchemaTyper(source), plan, settings, directory);
        var rendered = source.Schemas
            .Where(static schema => schema.WritesClass)
            .SelectMany(schema => ClassesOf(source, schema))
            .Select(model => Render(context, model))
            .ToList();

        var sources = rendered.Select(static item => item.Source).ToList();
        sources.AddRange(ScalarRootSources(source, directory, settings));

        return (sources, rendered.SelectMany(static item => item.Warnings).ToList());
    }

    /// <summary>
    /// The files for every root a position has named and no file carries yet: a root that declares
    /// no class of its own is carried by a type named after it, written only once something names
    /// it. One root's type can name another — a map whose values reference a second root, or a map
    /// whose values reference itself — so the files for whatever one root noted come next.
    /// </summary>
    public static IReadOnlyList<GeneratedSource> ScalarRootSources(
        DocumentPlan source,
        string directory,
        CodeGenSettings settings)
    {
        if (source.ScalarRoots.Take() is not { } root)
        {
            return [];
        }

        return
        [
            .. ScalarRootEmitter.Emit(directory, settings, root),
            .. ScalarRootSources(source, directory, settings),
        ];
    }

    /// <summary>
    /// The classes one schema is written as: the class the document declares, and the request-side
    /// class beside it when an operation names it on both sides and a flag separates the two.
    /// </summary>
    private static IEnumerable<ModelClass> ClassesOf(DocumentPlan source, SchemaInfo schema)
    {
        var primary = TypeName(schema.Name);
        yield return new ModelClass(schema, primary, source.Shapes.Primary(schema.Name), Variant: false);
        if (source.Shapes.RequestType(primary) is { } requestType)
        {
            yield return new ModelClass(schema, requestType, WireSide.Request, Variant: true);
        }
    }

    /// <summary>
    /// Writes the class <paramref name="model"/> names. Its shape is the side of the wire it is
    /// written for, so a member the side never carries is left out, and its variant flag marks the
    /// request-side class of a model both sides reach: it inherits from its base's request class and
    /// names the request class of every subtype its discriminator lists.
    /// </summary>
    private static (GeneratedSource Source, IReadOnlyList<string> Warnings) Render(
        Context context,
        ModelClass model)
    {
        var schema = model.Schema;
        var variant = model.Variant;
        var writer = CodeWriter.Empty;
        writer = writer.WithLine(string.IsNullOrWhiteSpace(schema.Description)
            ? $"/// <summary>Model for the <c>{Naming.Xml(schema.Name)}</c> schema.</summary>"
            : $"/// <summary>{Naming.Summary(schema.Description)}</summary>");

        if (Examples.Of(schema.Shape, context.Source.Root) is { } modelExample)
        {
            writer = writer.WithLine($"/// <remarks>{Examples.Sentence(modelExample)}</remarks>");
        }

        // A condition that requires a member cannot become `required` in C# — the branch may not
        // apply — so the class states the invariant instead of dropping it.
        var invariants = Constraints.Invariants(schema.Shape, context.Source);
        if (invariants.Count > 0)
        {
            writer = writer.WithLine($"/// <remarks>{string.Join(" ", invariants)}</remarks>");
        }

        var derived = context.Plan.Roots.GetValueOrDefault(schema.Name);

        var warnings = new List<string>(variant ? [] : WarningsAboutFurtherDiscriminatorBases(context, schema));
        if (derived is not null)
        {
            writer = writer.WithLine(
                $"[JsonPolymorphic(TypeDiscriminatorPropertyName = \"{Naming.Literal(derived.Property)}\")]");
            foreach (var (type, value) in derived.Types)
            {
                if (!variant)
                {
                    writer = writer.WithLine($"[JsonDerivedType(typeof({type}), \"{Naming.Literal(value)}\")]");
                }
                else if (context.Source.Shapes.RequestType(type) is { } requestType)
                {
                    writer = writer.WithLine($"[JsonDerivedType(typeof({requestType}), \"{Naming.Literal(value)}\")]");
                }
            }

            if (!variant)
            {
                warnings.AddRange(derived.Warnings);
            }
        }

        if (schema.Deprecated)
        {
            writer = writer.WithLine(Deprecation.Attribute);
        }

        var baseName = BaseType(context, model);
        writer = schema.Root is SchemaRoot.Tuple
            ? WritePositions(writer, context, model)
            : writer.WithBlock(
                baseName is null
                    ? $"public partial record {model.Name}"
                    : $"public partial record {model.Name} : {baseName}",
                body => WriteProperties(body, context, model));

        var domain = variant ? ModelDirection.Requests : context.Settings.ModelDomain(model.Name);
        if (!variant && context.Settings.ModelDomainMissed?.Invoke(model.Name) == true)
        {
            warnings.Add($"no model domain for {schema.Name}; writing it to {domain}.");
        }

        return (
            GeneratedFile.Render(
                writer,
                Path.Combine(context.Directory, domain, context.Settings.FileName(model.Name)),
                context.Settings.ContractsNamespace,
                NamesObsoleteModel(context, schema, derived)),
            warnings);
    }

    /// <summary>
    /// Writes a root whose <c>prefixItems</c> types its positions: a positional record read through
    /// a converter of its own, so the value crosses the wire as the JSON array the document
    /// declares while a caller reads each position by the name of its member.
    /// </summary>
    private static CodeWriter WritePositions(CodeWriter writer, Context context, ModelClass model)
    {
        var schema = model.Schema;
        var plan = PositionsOf(context, model);
        var declared = string.Join(
            ", ",
            plan.Members.Select(static member => member.Type + " " + member.Name));

        if (schema.Deprecated)
        {
            writer = writer.WithLine(Deprecation.Attribute);
        }

        writer = writer.WithLine(
            "/// <remarks>Written as a JSON array whose members read the document's positions.</remarks>");
        foreach (var remark in Constraints.Of(schema.Shape, new CsType.Model(model.Name), context.Source).Remarks)
        {
            writer = writer.WithLine($"/// <remarks>{remark}</remarks>");
        }

        foreach (var member in plan.Members)
        {
            writer = writer.WithLine($"/// <param name=\"{member.Name}\">{member.Description}</param>");
        }

        writer = writer
            .WithLine($"[JsonConverter(typeof({model.Name}.Converter))]")
            .WithLine($"public partial record {model.Name}({declared})")
            .WithLine("{")
            .WithIndent();

        writer = WriteConverter(writer, model, plan);

        return writer
            .WithOutdent()
            .WithLine("}");
    }

    /// <summary>One member of a positional record, and the sentence that documents it.</summary>
    private sealed record Position(string Name, string Type, string Description, bool Required);

    /// <summary>The members a positional record declares, and the element type its tail keeps, if it has one.</summary>
    private sealed record PositionsPlan(IReadOnlyList<Position> Members, string? TailElement);

    /// <summary>
    /// The members the record declares: one per <c>prefixItems</c> entry — optional when the document
    /// lets the array be shorter than its positions — and then the tail the <c>items</c> schema types,
    /// which a document writes as <c>false</c> to forbid elements past the positions.
    /// </summary>
    private static PositionsPlan PositionsOf(Context context, ModelClass model)
    {
        var schema = model.Schema;
        var shapes = PrefixItems(schema.Shape);
        var minimum = MinimumItems(schema.Shape);
        var members = shapes
            .Select((shape, index) =>
            {
                var registered = index < schema.TupleItems.Count ? schema.TupleItems[index] : string.Empty;
                var type = context.Typer.Map(shape, inline: registered.Length == 0 ? null : registered);
                var required = index < minimum && !SchemaTypes.Nullable(shape);
                return new Position(
                    $"Item{index + 1}",
                    required ? type.Text : type.Text + "?",
                    Describe(shape) ?? $"The value at position {index + 1}.",
                    required);
            })
            .ToList();

        string? tailElement = null;
        if (TailShape(schema.Shape) is { } tail)
        {
            var declared = context.Typer.Map(
                tail,
                inline: schema.TupleTail.Length == 0 ? null : schema.TupleTail);
            tailElement = SchemaTypes.Nullable(tail) ? declared.Text + "?" : declared.Text;
            members.Add(new Position(
                "AdditionalItems",
                new CsType.List(declared, SchemaTypes.Nullable(tail)).Text + "?",
                "The elements past the typed positions.",
                Required: false));
        }

        return new PositionsPlan(members, tailElement);
    }

    /// <summary>
    /// Writes the converter the record carries: the array is read position by position into the
    /// record's members and written back the same way, so a document that describes a tuple crosses
    /// the wire as one rather than as an object.
    /// </summary>
    private static CodeWriter WriteConverter(CodeWriter writer, ModelClass model, PositionsPlan plan)
    {
        var name = model.Name;
        var tail = plan.TailElement is not null;
        var positions = tail ? plan.Members.Take(plan.Members.Count - 1).ToList() : plan.Members;
        var arguments = plan.Members
            .Select(static member => Naming.Camel(member.Name))
            .ToList();

        writer = writer
            .WithLine("/// <summary>Reads and writes the record as the JSON array the document declares.</summary>")
            .WithLine($"private sealed class Converter : JsonConverter<{name}>")
            .WithLine("{")
            .WithIndent()
            .WithLine("/// <summary>Reads the array's positions into the record.</summary>")
            .WithLine($"public override {name} Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)")
            .WithLine("{")
            .WithIndent()
            .WithLine("if (reader.TokenType != JsonTokenType.StartArray)")
            .WithLine("{")
            .WithIndent()
            .WithLine($"throw new JsonException(\"A {name} is written as a JSON array.\");")
            .WithOutdent()
            .WithLine("}")
            .WithLine();

        for (var index = 0; index < positions.Count; index++)
        {
            var position = positions[index];
            var variable = Naming.Camel(position.Name);
            if (position.Required)
            {
                var count = index + 1;
                writer = writer
                    .WithLine($"var {variable} = Next(ref reader)")
                    .WithIndent()
                    .WithLine($"? ReadItem<{position.Type}>(ref reader, options)")
                    .WithLine($": throw new JsonException(\"A {name} needs at least {count} " +
                        $"{(count == 1 ? "element" : "elements")}.\");")
                    .WithOutdent();
            }
            else
            {
                writer = writer.WithLine(
                    $"var {variable} = Next(ref reader) ? ReadItem<{position.Type}>(ref reader, options) : default;");
            }
        }

        if (plan.TailElement is { } tailElement)
        {
            writer = writer
                .WithLine($"var additionalItems = new List<{tailElement}>();")
                .WithLine("while (Next(ref reader))")
                .WithLine("{")
                .WithIndent()
                .WithLine($"additionalItems.Add(ReadItem<{tailElement}>(ref reader, options));")
                .WithOutdent()
                .WithLine("}");
        }
        else
        {
            writer = writer
                .WithLine("if (Next(ref reader))")
                .WithLine("{")
                .WithIndent()
                .WithLine($"throw new JsonException(\"A {name} holds {positions.Count} " +
                    $"{(positions.Count == 1 ? "element" : "elements")} and no more.\");")
                .WithOutdent()
                .WithLine("}");
        }

        writer = writer
            .WithLine()
            .WithLine($"return new {name}({string.Join(", ", arguments)});")
            .WithOutdent()
            .WithLine("}")
            .WithLine()
            .WithLine("/// <summary>Writes the record as the array its positions describe.</summary>")
            .WithLine($"public override void Write(Utf8JsonWriter writer, {name} value, JsonSerializerOptions options)")
            .WithLine("{")
            .WithIndent()
            .WithLine("writer.WriteStartArray();");

        // A document may accept a shorter array than its positions, so a trailing position that holds
        // nothing is left out rather than written as a null the document may not allow there.
        var head = 0;
        while (head < positions.Count && positions[head].Required)
        {
            head++;
        }

        for (var index = 0; index < head; index++)
        {
            writer = writer.WithLine($"WriteItem(writer, value.{positions[index].Name}, options);");
        }

        if (head < positions.Count)
        {
            writer = writer.WithLine($"var written = {head};");
            for (var index = head; index < positions.Count; index++)
            {
                writer = writer
                    .WithLine($"if (value.{positions[index].Name} is not null)")
                    .WithLine("{")
                    .WithIndent()
                    .WithLine($"written = {index + 1};")
                    .WithOutdent()
                    .WithLine("}");
            }

            for (var index = head; index < positions.Count; index++)
            {
                writer = writer
                    .WithLine($"if (written >= {index + 1})")
                    .WithLine("{")
                    .WithIndent()
                    .WithLine($"WriteItem(writer, value.{positions[index].Name}, options);")
                    .WithOutdent()
                    .WithLine("}");
            }
        }

        if (tail)
        {
            writer = writer
                .WithLine("if (value.AdditionalItems is { } additionalItems)")
                .WithLine("{")
                .WithIndent()
                .WithLine("foreach (var element in additionalItems)")
                .WithLine("{")
                .WithIndent()
                .WithLine("WriteItem(writer, element, options);")
                .WithOutdent()
                .WithLine("}")
                .WithOutdent()
                .WithLine("}");
        }

        return writer
            .WithLine()
            .WithLine("writer.WriteEndArray();")
            .WithOutdent()
            .WithLine("}")
            .WithLine()
            .WithLine("/// <summary>Moves to the next element, answering whether the array holds one.</summary>")
            .WithLine("private static bool Next(ref Utf8JsonReader reader)")
            .WithLine("{")
            .WithIndent()
            .WithLine("reader.Read();")
            .WithLine("return reader.TokenType != JsonTokenType.EndArray;")
            .WithOutdent()
            .WithLine("}")
            .WithLine()
            .WithLine("/// <summary>Reads one value through the metadata the options resolve, so no reflection is needed.</summary>")
            .WithLine("private static T ReadItem<T>(ref Utf8JsonReader reader, JsonSerializerOptions options) =>")
            .WithIndent()
            .WithLine("(T)JsonSerializer.Deserialize(ref reader, options.GetTypeInfo(typeof(T))!)!;")
            .WithOutdent()
            .WithLine()
            .WithLine("/// <summary>Writes one value through the metadata the options resolve.</summary>")
            .WithLine("private static void WriteItem<T>(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>")
            .WithIndent()
            .WithLine("JsonSerializer.Serialize(writer, value, options.GetTypeInfo(typeof(T))!);")
            .WithOutdent()
            .WithOutdent()
            .WithLine("}");
    }

    /// <summary>The schemas a tuple writes at its positions, in the order the document spells them.</summary>
    private static IReadOnlyList<JsonElement> PrefixItems(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("prefixItems", out var prefix) &&
        prefix.ValueKind == JsonValueKind.Array
            ? prefix.EnumerateArray().ToList()
            : [];

    /// <summary>
    /// The <c>items</c> schema the elements past the positions carry, or <see langword="null"/> when
    /// the document forbids any: <c>items: false</c>. An absent keyword leaves them unconstrained, so
    /// the default element names no type and they are kept as raw JSON.
    /// </summary>
    private static JsonElement? TailShape(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!schema.TryGetProperty("items", out var items))
        {
            return default(JsonElement);
        }

        return items.ValueKind == JsonValueKind.False ? null : items;
    }

    /// <summary>The least number of elements the document accepts, or zero when it names none.</summary>
    private static int MinimumItems(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("minItems", out var minimum) &&
        minimum.ValueKind == JsonValueKind.Number &&
        minimum.TryGetInt32(out var count) &&
        count > 0
            ? count
            : 0;

    private static string? Describe(JsonElement shape) =>
        shape.ValueKind == JsonValueKind.Object &&
        shape.TryGetProperty("description", out var description) &&
        description.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(description.GetString())
            ? Naming.Summary(description.GetString()!)
            : null;

    /// <summary>
    /// The base the class derives from: the class the document declares for a response-side shape,
    /// and the request-side class of the same base for a request-side one. A base no request-side
    /// class exists for keeps the class the document declares, so the hierarchy still holds.
    /// </summary>
    private static string? BaseType(Context context, ModelClass model)
    {
        if (model.Schema.BaseReference is not { } reference ||
            context.Source.TypeNameOf(reference) is not { } primary)
        {
            return null;
        }

        return model.Variant ? context.Source.Shapes.RequestType(primary) ?? primary : primary;
    }

    /// <summary>
    /// True when the file names a type the document deprecates: its own class, a base it derives
    /// from, a descendant its discriminator attribute names, or a property typed with one.
    /// </summary>
    private static bool NamesObsoleteModel(Context context, SchemaInfo schema, DerivedPlan? derived) =>
        schema.Deprecated ||
        (schema.BaseReference is { } baseReference &&
            context.Source.SchemaOf(baseReference)?.Deprecated == true) ||
        (derived is not null && derived.Descendants.Any(descendant =>
            context.Source.ByName.GetValueOrDefault(descendant)?.Deprecated == true)) ||
        schema.TupleItems.Any(name => context.Source.ByName.GetValueOrDefault(name)?.Deprecated == true) ||
        context.Source.ByName.GetValueOrDefault(schema.TupleTail)?.Deprecated == true ||
        schema.Properties.Any(property => Deprecation.NamesDeprecatedModel(context.Source, property.Schema));

    private static CodeWriter WriteProperties(
        CodeWriter writer,
        Context context,
        ModelClass model)
    {
        var schema = model.Schema;
        var inherited = InheritedPropertyNames(context, model);
        var polymorphic = context.Plan.Roots.ContainsKey(schema.Name);
        var used = new HashSet<string>(inherited, StringComparer.Ordinal);
        var wrote = false;

        foreach (var property in schema.Properties)
        {
            if (polymorphic && property.JsonName == "$type")
            {
                continue;
            }

            if (inherited.Contains(property.JsonName) || !ModelShapes.Keeps(property, model.Shape))
            {
                continue;
            }

            if (wrote)
            {
                writer = writer.WithLine();
            }

            wrote = true;

            var name = Naming.Property(property.JsonName);
            if (name == model.Name)
            {
                name += "_";
            }

            while (!used.Add(name))
            {
                name += "_";
            }

            // A member keeps the class the document declares whichever shape writes it: a nested
            // object is usually a reference by identity, so a request that names a project must
            // still be able to hold its id. Only the root of a payload is written in its side's
            // shape.
            var type = context.Typer.Map(property.Schema, inline: property.Model);

            // A $ref carries nothing of its own, so the value it names keeps its own direction
            // flags and allowed values: the component root is where a document usually says them.
            var referenced = ReferencedSchema(context, property.Schema);
            var readOnly = property.ReadOnly ||
                Carries(context, referenced, static schema => schema.ReadOnly);

            var optional = !property.Required || property.Nullable || type is CsType.RawJson;
            var typeName = optional ? type.Text + "?" : type.Text;

            // required beside readOnly means the server always writes the field and a caller never
            // does, so holding the caller to it would demand a value it cannot know and make the
            // reader throw when a response leaves the field out. Only a required writable property
            // is required in C#, and a required member needs no initializer for the compiler.
            var required = !optional && !readOnly;
            var modifier = required ? "required " : string.Empty;
            var initializer = !required && !optional && HoldsReference(type) ? " = default!;" : string.Empty;

            writer = writer.WithLine(string.IsNullOrWhiteSpace(property.Description)
                ? $"/// <summary>The <c>{Naming.Xml(property.JsonName)}</c> field.</summary>"
                : $"/// <summary>{Naming.Summary(property.Description)}</summary>");

            // A keyword the document writes at the position, at the component it names or in an
            // allOf part constrains the member, so it is read beside the direction flags above.
            var constraints = Constraints.Of(property.Schema, type, context.Source);

            // A const pins the member's value: it is neither optional nor required, because a
            // caller cannot choose it and a field the server leaves out means the same value.
            if (constraints.Literal is { } pinned)
            {
                optional = false;
                typeName = type.Text;
                required = false;
                modifier = string.Empty;
                initializer = $" = {pinned};";
            }
            string[] remarks =
            [
                .. Remarks(
                    readOnly,
                    property.WriteOnly || Carries(context, referenced, static schema => schema.WriteOnly),
                    AllowedValues(property.Schema) ??
                        (referenced is null ? null : AllowedValues(referenced.Shape))),
                .. constraints.Remarks,
            ];

            if (remarks.Length > 0)
            {
                writer = writer.WithLine($"/// <remarks>{Naming.Xml(string.Join(" ", remarks))}</remarks>");
            }

            // An example keeps the markup that sets it apart, so it is written beside the plain
            // remarks rather than through the reader that strips a tag.
            var example = Examples.Of(property.Schema, context.Source.Root) ??
                (referenced is null ? null : Examples.Of(referenced.Shape, context.Source.Root));
            if (Examples.Sentence(example) is { } exampleLine)
            {
                writer = writer.WithLine($"/// <remarks>{exampleLine}</remarks>");
            }

            if (property.Deprecated || referenced?.Deprecated == true)
            {
                writer = writer.WithLine(Deprecation.Attribute);
            }

            foreach (var attribute in constraints.Attributes)
            {
                writer = writer.WithLine(attribute);
            }

            writer = writer.WithLine($"[JsonPropertyName(\"{Naming.Literal(property.JsonName)}\")]");
            writer = writer.WithLine($"public {modifier}{typeName} {name} {{ get; init; }}{initializer}");
        }

        return writer;
    }

    /// <summary>True when the written type is a reference type, so a non-nullable one needs a value.</summary>
    private static bool HoldsReference(CsType type) => type switch
    {
        CsType.Model => true,
        CsType.List => true,
        CsType.Map => true,
        CsType.Scalar { Kind: CsType.ScalarKind.String or CsType.ScalarKind.Bytes or CsType.ScalarKind.Stream } => true,
        _ => false,
    };

    /// <summary>
    /// The members a base already writes, so the class does not declare them twice. A member the
    /// base's own shape leaves out is not inherited, so a narrower shape still declares the ones it
    /// carries — a write-only member a request writes but a response does not is one.
    /// </summary>
    private static HashSet<string> InheritedPropertyNames(Context context, ModelClass model) =>
        new(
            Ancestors(context, model.Schema).SelectMany(parent => parent.Properties
                .Where(property => ModelShapes.Keeps(property, BaseShape(context, parent, model.Variant)))
                .Select(static property => property.JsonName)),
            StringComparer.Ordinal);

    /// <summary>
    /// The shape the base chain is written in for this class: the request one when the class is the
    /// request-side class of a base that has one, and the base's own declared shape otherwise.
    /// </summary>
    private static WireSide? BaseShape(Context context, SchemaInfo parent, bool variant) =>
        variant && context.Source.Shapes.RequestType(TypeName(parent.Name)) is not null
            ? WireSide.Request
            : context.Source.Shapes.Primary(parent.Name);

    /// <summary>The base chain of <paramref name="schema"/>, nearest first.</summary>
    private static IEnumerable<SchemaInfo> Ancestors(Context context, SchemaInfo schema)
    {
        var current = schema.BaseName;
        while (current is not null && context.Source.ByName.TryGetValue(current, out var parent))
        {
            yield return parent;
            current = parent.BaseName;
        }
    }

    /// <summary>The remark sentences a property carries, in the order the tag spells them.</summary>
    private static string[] Remarks(bool readOnly, bool writeOnly, string? allowed) =>
        [.. Flag(readOnly, "Read-only."), .. Flag(writeOnly, "Write-only."), .. Flag(allowed is not null, allowed)];

    private static string[] Flag(bool on, string? text) => on && text is not null ? [text] : [];

    /// <summary>
    /// Reports a discriminator base that arrives only as a further <c>allOf</c> base. A C# class has
    /// one base, so the subtype cannot join that hierarchy and would silently stay outside it.
    /// </summary>
    private static IReadOnlyList<string> WarningsAboutFurtherDiscriminatorBases(
        Context context,
        SchemaInfo schema)
    {
        if (schema.ExtraBaseReferences.Count == 0)
        {
            return [];
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        return schema.ExtraBaseReferences
            .Select(reference => context.Source.SchemaOf(reference))
            .OfType<SchemaInfo>()
            .SelectMany(source => WarningsAboutFurtherBase(context, schema, source, visited, reported))
            .ToList();
    }

    private static IReadOnlyList<string> WarningsAboutFurtherBase(
        Context context,
        SchemaInfo owner,
        SchemaInfo source,
        HashSet<string> visited,
        HashSet<string> reported)
    {
        if (!visited.Add(source.Name))
        {
            return [];
        }

        IReadOnlyList<string> self = source.DiscriminatorProperty is not null &&
            !DerivesFrom(context, owner, source.Name) &&
            reported.Add(source.Name)
                ? [$"{owner.Name}: further allOf base {source.Name} carries a discriminator, but a C# " +
                   $"class has one base; {source.Name} gets no subtype for {owner.Name}."]
                : [];

        var parent = source.BaseReference is not null &&
            context.Source.SchemaOf(source.BaseReference) is { } target
                ? WarningsAboutFurtherBase(context, owner, target, visited, reported)
                : [];

        var further = source.ExtraBaseReferences
            .Select(reference => context.Source.SchemaOf(reference))
            .OfType<SchemaInfo>()
            .SelectMany(inherited => WarningsAboutFurtherBase(context, owner, inherited, visited, reported))
            .ToList();

        return [.. self, .. parent, .. further];
    }

    /// <summary>True when <paramref name="name"/> is one of the C# bases of <paramref name="schema"/>.</summary>
    private static bool DerivesFrom(Context context, SchemaInfo schema, string name)
    {
        var current = schema.BaseName;
        while (current is not null && context.Source.ByName.TryGetValue(current, out var parent))
        {
            if (string.Equals(parent.Name, name, StringComparison.Ordinal))
            {
                return true;
            }

            current = parent.BaseName;
        }

        return false;
    }

    /// <summary>
    /// The schema a position names, resolved the way <see cref="SchemaTyper.Map"/> resolves it: a direct
    /// <c>$ref</c>, the first <c>$ref</c> an <c>allOf</c> carries (the form the sibling wrap
    /// writes), or the discriminated base a union is typed as.
    /// </summary>
    private static SchemaInfo? ReferencedSchema(Context context, JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (ReferenceOf(schema) is { } direct)
        {
            return context.Source.SchemaOf(direct);
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (ReferenceOf(part) is { } composed && context.Source.SchemaOf(composed) is { } target)
                {
                    return target;
                }
            }
        }

        return context.Source.UnionBase(schema);
    }

    /// <summary>
    /// A schema carries a direction flag when its own root says so or when an <c>allOf</c> base it
    /// composes does: the flag is an annotation, and a composed instance carries it.
    /// </summary>
    private static bool Carries(Context context, SchemaInfo? schema, Func<SchemaInfo, bool> flag) =>
        Carries(context, schema, flag, new HashSet<string>(StringComparer.Ordinal));

    private static bool Carries(
        Context context,
        SchemaInfo? schema,
        Func<SchemaInfo, bool> flag,
        HashSet<string> seen)
    {
        if (schema is null || !seen.Add(schema.Name))
        {
            return false;
        }

        if (flag(schema))
        {
            return true;
        }

        if (schema.BaseName is not null &&
            context.Source.ByName.TryGetValue(schema.BaseName, out var parent) &&
            Carries(context, parent, flag, seen))
        {
            return true;
        }

        return schema.ExtraBaseReferences.Any(reference =>
            context.Source.SchemaOf(reference) is { } further && Carries(context, further, flag, seen));
    }

    private static string? ReferenceOf(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("$ref", out var reference) &&
        reference.ValueKind == JsonValueKind.String
            ? reference.GetString()
            : null;

    private static string? AllowedValues(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("enum", out var allowed) &&
        allowed.ValueKind == JsonValueKind.Array &&
        allowed.GetArrayLength() > 0
            ? "Allowed values: " + string.Join(", ", allowed.EnumerateArray()
                .Select(static value => value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : value.GetRawText())) + "."
            : null;

    private static string TypeName(string schemaName) => Naming.Pascal(schemaName);

    /// <summary>The inputs one run reads, carried together so no method reaches for a field.</summary>
    private sealed record Context(
        DocumentPlan Source,
        SchemaTyper Typer,
        ModelPlan Plan,
        CodeGenSettings Settings,
        string Directory);

    /// <summary>
    /// One class the emitter writes for a schema: the class the document declares, or the
    /// request-side class beside it, with the side of the wire it is written for.
    /// </summary>
    private sealed record ModelClass(SchemaInfo Schema, string Name, WireSide? Shape, bool Variant);
}
