using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

internal static class SpecLoader
{
    private static readonly HashSet<string> VerbSet = new(StringComparer.OrdinalIgnoreCase)
    {
        "get", "put", "post", "delete", "options", "head", "patch", "trace", "query",
    };

    /// <summary>The operation keys a path item may hold.</summary>
    internal static ISet<string> Verbs => VerbSet;

    /// <summary>
    /// An HTTP method is sent as a token — the <c>tchar</c> set of RFC 9110 — which is the rule
    /// <c>HttpMethod</c> applies in its constructor. A key holding a space, a separator or a
    /// non-ASCII letter is not one, so an operation emitted from it would throw on every call
    /// rather than send anything.
    /// </summary>
    internal static bool IsMethodToken(string method)
    {
        if (method.Length == 0)
        {
            return false;
        }

        foreach (var character in method)
        {
            if (!Framework.IsAsciiLetterOrDigit(character) && "!#$%&'*+-.^_`|~".IndexOf(character) < 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Reads the document at <paramref name="path"/>. A document that cannot be read is a failure
    /// rather than an exception, so the caller decides what it is worth.
    /// </summary>
    public static Result<Spec, DocumentFailure> Load(
        string path,
        Func<string, Result<JsonObject, DocumentFailure>>? fetch = null)
    {
        // A document split across files or URLs reads like a bundle: every external reference is
        // imported beside the components before anything else looks at it.
        return SpecDocument.Load(path)
            .Bind(document => SpecReferences.Resolve(document, path, fetch))
            .Map(document => Load(JsonDocument.Parse(document.ToJsonString())));
    }

    public static Spec Load(JsonDocument document, string? fallbackBaseUrl = null)
    {
        var root = document.RootElement;
        var draft = new Draft(document)
        {
            DefaultBaseUrl = ReadBaseUrl(root, fallbackBaseUrl),
            Tags = ReadTagHierarchy(root),
        };

        if (root.TryGetProperty("components", out var components) &&
            components.ValueKind == JsonValueKind.Object)
        {
            if (components.TryGetProperty("schemas", out var schemas) &&
                schemas.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in schemas.EnumerateObject())
                {
                    draft.Add(ReadSchema(entry.Name, entry.Value));
                }
            }

            if (components.TryGetProperty("securitySchemes", out var schemes) &&
                schemes.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in schemes.EnumerateObject())
                {
                    draft.SecuritySchemes[entry.Name] = ReadSecurityScheme(entry.Name, entry.Value);
                }
            }
        }

        RegisterDefsModels(draft);
        PreferDiscriminatorBase(draft);
        ResolvePointers(draft);
        CollectChildren(draft);

        // C# has single inheritance, so properties of any further allOf base become own members.
        InheritExtraBaseProperties(draft);

        if (root.TryGetProperty("paths", out var paths) &&
            paths.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in paths.EnumerateObject())
            {
                // A Paths Object key is a template beginning with '/', or an extension whose value
                // this generator does not read; anything else is not a path to generate.
                if (!entry.Name.StartsWith('/'))
                {
                    continue;
                }

                ReadPath(draft, entry.Name, entry.Value, root);
            }
        }

        // A webhook is delivered by the server rather than called by the client, so its operations
        // are read into a list of their own: the payload is typed from them, but no method is.
        ReadWebhooks(draft, root);

        // The tags are read, so an operation that writes no externalDocs of its own can take the one
        // its first documented tag names.
        ApplyTagExternalDocs(draft);

        // A re-export that lists the same schemas, properties and paths in another order is the same
        // document, so every collection is put in one canonical order before any pass reads it:
        // otherwise the members move about and bury the real change in churn. Ordering here rather
        // than in an emitter keeps the names assigned downstream stable too — a duplicate method
        // suffix and a discriminator value shared by two schemas both used to go to whichever
        // entry came first.
        draft.Operations.Sort(static (left, right) =>
        {
            var byPath = string.CompareOrdinal(left.Path, right.Path);
            return byPath != 0 ? byPath : string.CompareOrdinal(left.Verb, right.Verb);
        });

        // A webhook arrives under a name rather than a route, so the name is the key that orders it.
        draft.Webhooks.Sort(static (left, right) =>
        {
            var byName = string.CompareOrdinal(left.Name, right.Name);
            return byName != 0 ? byName : string.CompareOrdinal(left.Operation.Verb, right.Operation.Verb);
        });

        // The inline models take names derived from the operation order, so they are registered
        // after that order is fixed and before the model list is sorted.
        RegisterInlineModels(draft);

        // A callback is delivered by the server, so its body is the payload a receiver reads: it
        // takes a model of its own even though the callback itself takes no method.
        RegisterCallbackModels(draft);

        // A webhook is delivered the same way, under a name rather than beside an operation, so its
        // body becomes the payload model its receiver names.
        RegisterWebhookModels(draft);

        // Every model is registered by now, so an $anchor or an $id can be answered with the class
        // its schema became before a base or a mapping target is read.
        RegisterAliases(draft);

        // An inline model is read after the first pass, so a base or a mapping target it names is
        // exchanged here too; every earlier pointer was already settled, so the call is a no-op
        // for them.
        ResolvePointers(draft);

        // Nullability written on a component schema belongs to the schema, not to the reference
        // that names it, so a property written as a $ref is read once the models exist.
        ResolvePropertyNullability(draft);

        return draft.Build();
    }

    /// <summary>
    /// A property written as a <c>$ref</c> carries no <c>type</c> or <c>nullable</c> of its own, so
    /// the nullability declared on the schema it names is read here. Without this pass a required
    /// property naming a nullable root is emitted non-nullable with <c>= default!</c>, while the
    /// same declaration written inline is nullable.
    /// </summary>
    private static void ResolvePropertyNullability(Draft draft)
    {
        foreach (var schema in draft.Schemas.ToList())
        {
            List<PropertyInfo>? resolved = null;
            for (var index = 0; index < schema.Properties.Count; index++)
            {
                var property = schema.Properties[index];
                if (property.Nullable || !NullableThrough(draft, property.Schema))
                {
                    continue;
                }

                resolved ??= [.. schema.Properties];
                resolved[index] = property with { Nullable = true };
            }

            if (resolved is not null)
            {
                draft.Replace(schema with { Properties = resolved });
            }
        }
    }

    /// <summary>
    /// True when the schema, or a schema it reaches by <c>$ref</c>, declares the value nullable. The
    /// walk is bounded by a model it has already named, so a chain that closes still answers.
    /// </summary>
    private static bool NullableThrough(Draft draft, JsonElement schema)
    {
        if (SchemaTypes.Reference(schema) is not { } reference)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var target = draft.SchemaOf(reference);
        while (target is not null && seen.Add(target.Name))
        {
            if (SchemaTypes.Nullable(target.Shape))
            {
                return true;
            }

            if (SchemaTypes.Reference(target.Shape) is not { } next)
            {
                return false;
            }

            reference = next;
            target = draft.SchemaOf(reference);
        }

        return false;
    }

    /// <summary>
    /// Registers the models a document writes outside <c>components.schemas</c>. A <c>$defs</c>
    /// container names schemas the document reaches by pointer, so each member becomes a model of
    /// its own: the <c>Tag</c> under <c>Pet</c> is <c>PetTag</c>, and one inside that member
    /// extends the name again. The walk starts at the document root and at every component schema,
    /// then follows every position below them, so a container written beside a property, an
    /// <c>items</c>, an <c>allOf</c> part or an inline body or response is read too (GAP-56).
    /// </summary>
    private static void RegisterDefsModels(Draft draft)
    {
        // The walk decides which synthesized name is free, so it runs in a fixed order: a
        // re-export that only moves a schema or a $defs member renames nothing.
        RegisterDefsAt(draft, string.Empty, draft.Document.RootElement, "#");

        foreach (var component in draft.Schemas
            .OrderBy(static schema => schema.Name, StringComparer.Ordinal)
            .ToList())
        {
            WalkPositions(
                draft,
                component,
                component.Shape,
                "#/components/schemas/" + Pointer(component.Name),
                component.TypeName);
        }

        RegisterParameterDefs(draft);
    }

    /// <summary>
    /// Reads one schema node's <c>$defs</c> container and every position below it, so a member
    /// becomes a model named after the node that holds the container and a property written inline
    /// becomes one named after the model that holds the property.
    /// </summary>
    private static void WalkPositions(
        Draft draft,
        SchemaInfo model,
        JsonElement node,
        string pointer,
        string owner)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        // The model an inline object at a property became is settled once the whole node is read,
        // so the walk collects the names and the model is rebuilt with them in one step.
        var models = new Dictionary<string, string>(StringComparer.Ordinal);
        WalkNode(draft, node, pointer, owner, models);

        // A tuple root names no member, but each position is a model of its own that the record
        // reads, so the walk registers them here the way a tuple below a property is registered.
        var tuple = model.IsTuple && model.TupleItems.Count == 0;
        if (models.Count == 0 && !tuple)
        {
            return;
        }

        draft.Replace(model with
        {
            Properties =
            [
                .. model.Properties.Select(property =>
                    models.TryGetValue(property.JsonName, out var name)
                        ? property with { Model = name }
                        : property),
            ],
            TupleItems = tuple ? RegisterTupleItems(draft, node, pointer, owner) : model.TupleItems,
            TupleTail = tuple ? RegisterTupleTail(draft, node, pointer, owner) : model.TupleTail,
        });
    }

    private static void WalkNode(
        Draft draft,
        JsonElement node,
        string pointer,
        string owner,
        Dictionary<string, string> models)
    {
        RegisterDefsAt(draft, owner, node, pointer);

        if (node.TryGetProperty("properties", out var properties) &&
            properties.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in properties.EnumerateObject()
                .OrderBy(static member => member.Name, StringComparer.Ordinal))
            {
                if (RegisterPosition(
                    draft,
                    entry.Value,
                    $"{pointer}/properties/{Pointer(entry.Name)}",
                    owner + Naming.Pascal(entry.Name)) is { } name)
                {
                    models[entry.Name] = name;
                }
            }
        }

        // A part contributes its keywords to the model it composes, and its own $defs container
        // still sits at its own pointer.
        if (node.TryGetProperty("allOf", out var allOf) &&
            allOf.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var part in allOf.EnumerateArray())
            {
                WalkNode(draft, part, $"{pointer}/allOf/{index}", owner, models);
                index++;
            }
        }

        // A $defs container below an items, a tuple position or a composition part is read too. The
        // value itself names no class here, since no property carries its name.
        foreach (var keyword in new[] { "items", "prefixItems", "additionalProperties", "anyOf", "oneOf", "not" })
        {
            if (!node.TryGetProperty(keyword, out var child))
            {
                continue;
            }

            if (child.ValueKind == JsonValueKind.Array)
            {
                var index = 0;
                foreach (var part in child.EnumerateArray())
                {
                    RegisterDefsBelow(draft, owner, part, $"{pointer}/{keyword}/{index}");
                    index++;
                }

                continue;
            }

            RegisterDefsBelow(draft, owner, child, $"{pointer}/{keyword}");
        }
    }

    /// <summary>
    /// Reads the <c>$defs</c> containers a position below a schema holds — a parameter's or a
    /// header's schema, an <c>items</c> or an <c>additionalProperties</c> value — without
    /// registering the inline object at that position as a class of its own. A member of such a
    /// container is registered, so a <c>$ref</c> into it is typed instead of falling back to raw
    /// JSON.
    /// </summary>
    private static void RegisterDefsBelow(Draft draft, string owner, JsonElement node, string pointer)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        RegisterDefsAt(draft, owner, node, pointer);

        foreach (var property in node.EnumerateObject())
        {
            var key = property.Name;
            var child = property.Value;
            if (key == "properties" && child.ValueKind == JsonValueKind.Object)
            {
                foreach (var member in child.EnumerateObject()
                    .OrderBy(static entry => entry.Name, StringComparer.Ordinal))
                {
                    RegisterDefsBelow(
                        draft,
                        owner + Naming.Pascal(member.Name),
                        member.Value,
                        $"{pointer}/properties/{Pointer(member.Name)}");
                }

                continue;
            }

            if (key is not ("items" or "prefixItems" or "additionalProperties" or "allOf" or "anyOf" or "oneOf" or "not"))
            {
                continue;
            }

            if (child.ValueKind == JsonValueKind.Array)
            {
                var index = 0;
                foreach (var part in child.EnumerateArray())
                {
                    RegisterDefsBelow(draft, owner, part, $"{pointer}/{key}/{index}");
                    index++;
                }
            }
            else
            {
                RegisterDefsBelow(draft, owner, child, $"{pointer}/{key}");
            }
        }
    }

    /// <summary>
    /// Registers the <c>$defs</c> containers written under a parameter or a header schema, which
    /// the model walk never visits: path-level and operation-level parameters, and the
    /// <c>components.parameters</c> and <c>components.headers</c> maps.
    /// </summary>
    private static void RegisterParameterDefs(Draft draft)
    {
        var root = draft.Document.RootElement;
        if (root.TryGetProperty("components", out var components) &&
            components.ValueKind == JsonValueKind.Object)
        {
            foreach (var folder in new[] { "parameters", "headers" })
            {
                if (!components.TryGetProperty(folder, out var entries) ||
                    entries.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                foreach (var entry in entries.EnumerateObject()
                    .OrderBy(static member => member.Name, StringComparer.Ordinal))
                {
                    if (entry.Value.ValueKind == JsonValueKind.Object &&
                        entry.Value.TryGetProperty("schema", out var schema))
                    {
                        RegisterDefsBelow(
                            draft,
                            Naming.Pascal(entry.Name),
                            schema,
                            $"#/components/{folder}/{Pointer(entry.Name)}/schema");
                    }
                }
            }

            // A component body or response is registered where an operation reaches it, so its
            // media schemas are not walked here: RegisterInlineModels owns that pointer.
        }

        if (!root.TryGetProperty("paths", out var paths) ||
            paths.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var path in paths.EnumerateObject()
            .OrderBy(static member => member.Name, StringComparer.Ordinal))
        {
            if (!path.Name.StartsWith('/') || path.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var owner = Naming.Pascal(path.Name);
            var pointer = "#/paths/" + Pointer(path.Name);
            RegisterParameterSchemas(draft, owner, path.Value, pointer);
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (operation.Value.ValueKind == JsonValueKind.Object)
                {
                    RegisterParameterSchemas(draft, owner, operation.Value, $"{pointer}/{operation.Name}");
                }
            }
        }
    }

    private static void RegisterParameterSchemas(
        Draft draft,
        string owner,
        JsonElement ownerNode,
        string pointer)
    {
        if (!ownerNode.TryGetProperty("parameters", out var parameters) ||
            parameters.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var index = 0;
        foreach (var parameter in parameters.EnumerateArray())
        {
            if (parameter.ValueKind == JsonValueKind.Object &&
                parameter.TryGetProperty("schema", out var schema))
            {
                RegisterDefsBelow(draft, owner, schema, $"{pointer}/parameters/{index}/schema");
            }

            index++;
        }
    }

    private static void RegisterDefsAt(Draft draft, string owner, JsonElement schema, string pointer)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty("$defs", out var defs) ||
            defs.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var entry in defs.EnumerateObject()
            .OrderBy(static member => member.Name, StringComparer.Ordinal))
        {
            var name = UniqueModelName(draft, owner + Naming.Pascal(entry.Name));
            var model = ReadSchema(name, entry.Value);
            var defPointer = $"{pointer}/$defs/{Pointer(entry.Name)}";
            var added = draft.Add(model, defPointer);
            WalkPositions(draft, added, entry.Value, defPointer, added.TypeName);
        }
    }

    /// <summary>
    /// Registers the schema written at one property, <c>items</c> or body position as a model when
    /// a class can hold it, and answers the name the position is typed as. An array answers for its
    /// items, so a property or body typed <c>List&lt;T&gt;</c> names the model its element is
    /// written as.
    /// </summary>
    private static string? RegisterPosition(
        Draft draft,
        JsonElement schema,
        string pointer,
        string stem)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        // Two operations can name the same body by $ref, and a position is only one schema: the
        // model registered for the first use is the one every later use is typed as.
        if (draft.ByPointer.TryGetValue(pointer, out var registered))
        {
            return registered.TypeName;
        }

        if (IsTupleSchema(schema))
        {
            // A container beside the array belongs to the array, not to its positions.
            RegisterDefsAt(draft, stem, schema, pointer);

            var tupleName = UniqueModelName(draft, stem);
            var tuple = ReadSchema(tupleName, schema) with
            {
                TupleItems = RegisterTupleItems(draft, schema, pointer, stem),
                TupleTail = RegisterTupleTail(draft, schema, pointer, stem),
            };
            return draft.Add(tuple, pointer).TypeName;
        }

        if (SchemaTypes.Name(schema) == "array")
        {
            // A container beside the array belongs to the array, not to its element type.
            RegisterDefsAt(draft, stem, schema, pointer);
            return schema.TryGetProperty("items", out var element)
                ? RegisterPosition(draft, element, $"{pointer}/items", stem + "Item")
                : null;
        }

        if (!IsInlineModel(schema))
        {
            // A union, a reference or a free-form object names no member a class could hold, but a
            // $defs container beside it still names models of its own.
            RegisterDefsAt(draft, stem, schema, pointer);
            return null;
        }

        var name = UniqueModelName(draft, stem);
        var model = ReadSchema(name, schema);
        var added = draft.Add(model, pointer);
        WalkPositions(draft, added, schema, pointer, added.TypeName);
        return added.TypeName;
    }

    /// <summary>
    /// True when the schema types an array by position: <c>prefixItems</c> lists a schema for each
    /// one, so a record rather than a list of one element type carries it. A document may leave
    /// <c>type</c> to the keyword, which only an array accepts.
    /// </summary>
    private static bool IsTupleSchema(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        SchemaTypes.Name(schema) is null or "array" &&
        schema.TryGetProperty("prefixItems", out var prefix) &&
        prefix.ValueKind == JsonValueKind.Array &&
        prefix.GetArrayLength() > 0;

    /// <summary>
    /// Registers the model an inline object at each <c>prefixItems</c> position is written as, in
    /// order, and answers the name each position is typed by — the empty string for one no class
    /// holds.
    /// </summary>
    private static IReadOnlyList<string> RegisterTupleItems(
        Draft draft,
        JsonElement schema,
        string pointer,
        string stem)
    {
        var names = new List<string>();
        if (!schema.TryGetProperty("prefixItems", out var prefix) ||
            prefix.ValueKind != JsonValueKind.Array)
        {
            return names;
        }

        foreach (var position in prefix.EnumerateArray())
        {
            var index = names.Count + 1;
            names.Add(RegisterPosition(
                draft,
                position,
                $"{pointer}/prefixItems/{index - 1}",
                stem + "Item" + index.ToString(CultureInfo.InvariantCulture)) ?? string.Empty);
        }

        return names;
    }

    /// <summary>
    /// Registers the model an inline object at the array's <c>items</c> tail is written as, and
    /// answers its name — the empty string when the tail is a scalar, a reference, a list or absent.
    /// </summary>
    private static string RegisterTupleTail(Draft draft, JsonElement schema, string pointer, string stem) =>
        schema.TryGetProperty("items", out var tail) && tail.ValueKind == JsonValueKind.Object
            ? RegisterPosition(draft, tail, $"{pointer}/items", stem + "Items") ?? string.Empty
            : string.Empty;

    /// <summary>
    /// True when the schema is an object written in place with a fixed member list — its own
    /// <c>properties</c> or those of an <c>allOf</c> part — and no reference anywhere, so a class
    /// can carry it. A union, a free-form object and a reference are typed another way.
    /// </summary>
    private static bool IsInlineModel(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            SchemaTypes.IsUnion(schema) ||
            SchemaTypes.Name(schema) is not (null or "object") ||
            HasReference(schema))
        {
            return false;
        }

        return HasProperties(schema);
    }

    private static bool HasReference(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (schema.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String)
        {
            return true;
        }

        if (schema.TryGetProperty("allOf", out var allOf) &&
            allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (HasReference(part))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasProperties(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (schema.TryGetProperty("properties", out var properties) &&
            properties.ValueKind == JsonValueKind.Object &&
            properties.EnumerateObject().Any())
        {
            return true;
        }

        if (schema.TryGetProperty("allOf", out var allOf) &&
            allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (HasProperties(part))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A name as a JSON pointer spells it.</summary>
    private static string Pointer(string name) =>
        name.Replace("~", "~0", StringComparison.Ordinal)
            .Replace("/", "~1", StringComparison.Ordinal);

    /// <summary>
    /// Registers each <c>$anchor</c> and <c>$id</c> that names a schema a class is written for,
    /// keyed by the reference that reaches it. JSON Schema lets a reference name a subschema by its
    /// anchor — <c>#tag</c> — or by the URI its <c>$id</c> declares, with a pointer or an anchor
    /// after it: <c>pet</c>, <c>pet#</c> and <c>pet#/properties/name</c>. A position that writes one
    /// is typed as the class the model stands for, the way it is for a component name. A schema no
    /// class holds registers nothing, so its reference stays untyped rather than naming a type that
    /// does not exist.
    /// </summary>
    private static void RegisterAliases(Draft draft)
    {
        var root = draft.Document.RootElement;
        if (root.ValueKind == JsonValueKind.Object)
        {
            Alias(draft, root, ("#", null, "#"));
        }
    }

    /// <summary>
    /// Reads one node and everything below it, the position holding the node's pointer from the
    /// document root, the <c>$id</c> whose scope it is written in and the pointer that declared that
    /// <c>$id</c>.
    /// </summary>
    private static void Alias(
        Draft draft,
        JsonElement node,
        (string Pointer, string? Uri, string UriPointer) position)
    {
        var (pointer, uri, uriPointer) = position;
        var scope = uri;
        var scopePointer = uriPointer;
        var model = node.ValueKind == JsonValueKind.Object ? draft.SchemaOf(pointer) : null;

        if (model is not null)
        {
            if (Text(node, "$anchor") is { Length: > 0 } anchor)
            {
                draft.ByPointer["#" + anchor] = model;
                if (uri is not null)
                {
                    draft.ByPointer[uri + "#" + anchor] = model;
                }
            }

            // A plain-name $id is the anchor spelling of the drafts before 2020-12.
            if (Text(node, "$id") is { Length: > 1 } legacy && legacy.StartsWith("#", StringComparison.Ordinal))
            {
                draft.ByPointer[legacy] = model;
            }
        }

        if (Text(node, "$id") is { Length: > 0 } id &&
            !id.StartsWith("#", StringComparison.Ordinal))
        {
            scope = id;
            scopePointer = pointer;
            if (model is not null)
            {
                draft.ByPointer[id] = model;
                draft.ByPointer[id + "#"] = model;
            }
        }

        // A pointer written after the $id names a position inside its scope, so it is the URI the
        // document declares plus the suffix the position adds.
        if (scope is not null &&
            pointer.Length > scopePointer.Length &&
            draft.SchemaOf(pointer) is { } nested)
        {
            draft.ByPointer[scope + "#" + pointer[scopePointer.Length..]] = nested;
        }

        switch (node.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in node.EnumerateObject())
                {
                    Alias(
                        draft,
                        property.Value,
                        ($"{pointer}/{Pointer(property.Name)}", scope, scopePointer));
                }

                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in node.EnumerateArray())
                {
                    Alias(draft, item, ($"{pointer}/{index}", scope, scopePointer));
                    index++;
                }

                break;
        }
    }

    /// <summary>
    /// A base or a discriminator target written as a pointer into a <c>$defs</c> container names a
    /// model registered under a name of its own, so the pointer is exchanged for that name before
    /// the lineage passes read <see cref="SchemaInfo.BaseName"/>. Only a model this document
    /// registers is one: a pointer that names nothing, such as an external file or a URL, keeps no
    /// name, because its tail could equal an unrelated local schema and make that class the base, or
    /// give a local subtype the discriminator value written for another document's schema.
    /// </summary>
    private static void ResolvePointers(Draft draft)
    {
        foreach (var schema in draft.Schemas.ToList())
        {
            if (schema.BaseReference is null && schema.DiscriminatorMapping.Count == 0)
            {
                continue;
            }

            var baseName = schema.BaseReference is { } baseReference
                ? draft.SchemaOf(baseReference)?.Name
                : schema.BaseName;
            var mapping = schema.DiscriminatorMapping.Count == 0
                ? schema.DiscriminatorMapping
                : schema.DiscriminatorMapping.ToDictionary(
                    static entry => entry.Key,
                    entry => draft.SchemaOf(entry.Value)?.Name ?? entry.Value,
                    StringComparer.Ordinal);

            if (baseName != schema.BaseName ||
                !NodeEquality.SameMap(mapping, schema.DiscriminatorMapping))
            {
                draft.Replace(schema with { BaseName = baseName, DiscriminatorMapping = mapping });
            }
        }
    }

    /// <summary>
    /// Extends the first further <c>allOf</c> base that anchors a discriminator, when the base the
    /// document wrote first anchors none. A C# class has one base, so a subtype that reaches the
    /// discriminated base only through a further base would sit outside the hierarchy that base
    /// declares: the base would name no type for it, and a reader would build the base class and drop
    /// the subtype's own members. The base it displaces keeps its members by the same copy every
    /// further base already gets.
    /// </summary>
    private static void PreferDiscriminatorBase(Draft draft)
    {
        foreach (var schema in draft.Schemas.ToList())
        {
            if (schema.ExtraBaseReferences.Count == 0 ||
                schema.BaseReference is not { } baseReference ||
                AnchorsDiscriminator(draft, baseReference))
            {
                continue;
            }

            if (schema.ExtraBaseReferences.FirstOrDefault(reference =>
                    !Extends(draft, schema, reference) &&
                    !Reaches(draft, reference, schema.Name) &&
                    AnchorsDiscriminator(draft, reference)) is not { } promoted)
            {
                continue;
            }

            draft.Replace(schema with
            {
                BaseReference = promoted,
                ExtraBaseReferences =
                [
                    baseReference,
                    .. schema.ExtraBaseReferences.Where(reference => !SameTarget(draft, reference, promoted)),
                ],
            });
        }
    }

    /// <summary>True when the bases a reference names carry a discriminator anywhere in their chain.</summary>
    private static bool AnchorsDiscriminator(Draft draft, string reference) =>
        Chain(draft, reference).Any(static schema => schema.DiscriminatorProperty is not null);

    /// <summary>True when <paramref name="name"/> is one of the models a reference reaches.</summary>
    private static bool Reaches(Draft draft, string reference, string name) =>
        Chain(draft, reference).Any(schema => string.Equals(schema.Name, name, StringComparison.Ordinal));

    /// <summary>True when the class already extends the model a reference names, near or further.</summary>
    private static bool Extends(Draft draft, SchemaInfo schema, string reference)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = schema.BaseReference;
        while (current is not null && visited.Add(current))
        {
            if (SameTarget(draft, current, reference))
            {
                return true;
            }

            current = draft.SchemaOf(current)?.BaseReference;
        }

        return false;
    }

    /// <summary>
    /// The models a reference reaches through the bases it names: the one it points at and every base
    /// above it, near or further, once each. A reference that names no model contributes nothing.
    /// </summary>
    private static IReadOnlyList<SchemaInfo> Chain(Draft draft, string reference)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var reached = new List<SchemaInfo>();
        var pending = new Stack<string>();
        pending.Push(reference);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (!visited.Add(current) || draft.SchemaOf(current) is not { } schema)
            {
                continue;
            }

            reached.Add(schema);
            if (schema.BaseReference is { } baseReference)
            {
                pending.Push(baseReference);
            }

            foreach (var further in schema.ExtraBaseReferences)
            {
                pending.Push(further);
            }
        }

        return reached;
    }

    /// <summary>
    /// True when two references name the same model. A pointer into a <c>$defs</c> container and a
    /// component name can reach the one schema, so the resolved name decides it when both resolve.
    /// </summary>
    private static bool SameTarget(Draft draft, string left, string right) =>
        string.Equals(
            draft.SchemaOf(left)?.Name ?? left,
            draft.SchemaOf(right)?.Name ?? right,
            StringComparison.Ordinal);

    /// <summary>
    /// Names the subtypes of each discriminated base: a base keeps the children that name it, so a
    /// class can declare its derived types. Nothing else reads a child list.
    /// </summary>
    private static void CollectChildren(Draft draft)
    {
        var children = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var schema in draft.Schemas)
        {
            if (schema.BaseName is null || !draft.ByName.ContainsKey(schema.BaseName))
            {
                continue;
            }

            if (!children.TryGetValue(schema.BaseName, out var names))
            {
                children[schema.BaseName] = names = [];
            }

            names.Add(schema.Name);
        }

        foreach (var entry in children)
        {
            draft.Replace(draft.ByName[entry.Key] with { Children = entry.Value });
        }
    }

    /// <summary>
    /// Registers an inline object at a request body or a response root as a model of its own, so
    /// the operation names a class instead of <c>JsonElement</c>. Every position below the root is
    /// read the same way, and a root written as an array names the model its elements are. Only a
    /// schema a class can hold qualifies — an object written in place with a fixed set of
    /// properties — and only under a JSON representation: a form or multipart body keeps the shape
    /// it had. The name is the operation's method name without its <c>Async</c> ending, plus the
    /// position: <c>GetThingsResponse</c> for a response, <c>PostThingsRequest</c> for inline body,
    /// <c>GetThingsProblem</c> for the <c>application/problem+json</c> failure body.
    /// </summary>
    private static void RegisterInlineModels(Draft draft)
    {
        for (var index = 0; index < draft.Operations.Count; index++)
        {
            var operation = draft.Operations[index];
            var stem = MethodStem(operation);
            var body = operation.Body;
            var response = operation.Response;

            if (body is { Kind: BodyKind.Json } inlineBody)
            {
                // A sequential body registers the schema of one entry at the pointer the document
                // writes `itemSchema` at, and that entry model is what the body is typed by, as the
                // element of an array body already is.
                var position = inlineBody.IsSequence ? inlineBody.ItemSchema : inlineBody.Schema;
                var stemOfEntry = inlineBody.IsSequence ? stem + "RequestItem" : stem + "Request";
                if (RegisterPosition(
                        draft,
                        position,
                        inlineBody.SchemaPointer ?? "#/components/requestBodies/inline",
                        stemOfEntry) is { } bodyModel)
                {
                    body = inlineBody with { Model = bodyModel };
                }
            }

            if (response.Schema is { } schema &&
                MediaTypes.KindOf(response.ContentType, schema) == BodyKind.Json &&
                RegisterPosition(
                    draft,
                    schema,
                    response.SchemaPointer ?? "#/components/responses/inline",
                    stem + "Response") is { } responseModel)
            {
                response = response with { Model = responseModel };
            }

            // The problem body is registered at its own position, so a failure object written inline
            // on a 4xx becomes a class the same way an inline success body does; a $ref names the
            // component class it points at and registers nothing.
            var problem = operation.Problem;
            if (problem is not null &&
                RegisterPosition(
                    draft,
                    problem.Schema,
                    problem.SchemaPointer ?? "#/components/responses/inlineProblem",
                    stem + "Problem") is { } problemModel)
            {
                problem = problem with { Model = problemModel };
            }

            if (body != operation.Body || response != operation.Response || problem != operation.Problem)
            {
                draft.Operations[index] = operation with
                {
                    Body = body,
                    Response = response,
                    Problem = problem,
                };
            }
        }
    }

    /// <summary>
    /// Registers each callback operation's JSON request body as a model of its own, so the route
    /// the server delivers to names the payload it delivers. A callback takes no method, so this
    /// model is the one type it contributes; the name is the callback key plus <c>Payload</c>, and a
    /// document that already has that schema keeps it the way an inline body does.
    /// </summary>
    private static void RegisterCallbackModels(Draft draft)
    {
        for (var index = 0; index < draft.Operations.Count; index++)
        {
            var operation = draft.Operations[index];
            if (operation.Callbacks.Count == 0)
            {
                continue;
            }

            var callbacks = operation.Callbacks.ToList();
            for (var position = 0; position < callbacks.Count; position++)
            {
                var callback = callbacks[position];
                if (callback.Operation.Body is not { Kind: BodyKind.Json } body ||
                    RegisterPosition(
                        draft,
                        body.IsSequence ? body.ItemSchema : body.Schema,
                        body.SchemaPointer ?? $"#/callbacks/{Pointer(callback.Name)}/requestBody",
                        body.IsSequence
                            ? Naming.Pascal(callback.Name) + "PayloadItem"
                            : Naming.Pascal(callback.Name) + "Payload") is not { } model)
                {
                    continue;
                }

                callbacks[position] = callback with
                {
                    Operation = callback.Operation with { Body = body with { Model = model } },
                };
            }

            draft.Operations[index] = operation with { Callbacks = callbacks };
        }
    }

    /// <summary>
    /// Registers each webhook's JSON request body as a model of its own, so the receiver a webhook
    /// yields names the payload the server sends. A webhook takes no method, so this model is the
    /// one type it contributes; the name is the webhook key plus <c>Payload</c>, and a document that
    /// already has that schema keeps it the way an inline body does.
    /// </summary>
    private static void RegisterWebhookModels(Draft draft)
    {
        for (var index = 0; index < draft.Webhooks.Count; index++)
        {
            var webhook = draft.Webhooks[index];
            if (webhook.Operation.Body is not { Kind: BodyKind.Json } body ||
                RegisterPosition(
                    draft,
                    body.IsSequence ? body.ItemSchema : body.Schema,
                    body.SchemaPointer ?? $"#/webhooks/{Pointer(webhook.Name)}/requestBody",
                    body.IsSequence
                        ? Naming.Pascal(webhook.Name) + "PayloadItem"
                        : Naming.Pascal(webhook.Name) + "Payload") is not { } model)
            {
                continue;
            }

            draft.Webhooks[index] = webhook with
            {
                Operation = webhook.Operation with { Body = body with { Model = model } },
            };
        }
    }

    private static string MethodStem(OperationInfo operation)
    {
        const string ending = "Async";
        var method = OperationPlan.BuildMethodName(operation);
        return method.EndsWith(ending, StringComparison.Ordinal) ? method[..^ending.Length] : method;
    }

    /// <summary>
    /// A synthesized name shares the namespace of the component models, so a document that already
    /// has a schema by that name keeps it and the inline one takes a numeric suffix, the way two
    /// operations that would share a method name do.
    /// </summary>
    private static string UniqueModelName(Draft draft, string stem)
    {
        var used = new HashSet<string>(
            draft.Schemas.Select(static schema => schema.TypeName),
            StringComparer.Ordinal);
        var candidate = stem;
        for (var suffix = 2; !used.Add(candidate); suffix++)
        {
            candidate = stem + suffix.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    /// <summary>
    /// The model name a schema's own <c>title</c> gives it, or <see langword="null"/> when it writes
    /// none: a title is the name the document means the type to read by, so it is repaired the way
    /// any other name is. A title that repairs to no letter is no name at all, so it is ignored.
    /// </summary>
    private static string? TitleStem(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty("title", out var title) ||
            title.ValueKind != JsonValueKind.String ||
            title.GetString() is not { } text ||
            string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return Naming.Pascal(text);
    }

    private static string? ReadBaseUrl(JsonElement root, string? fallbackBaseUrl) =>
        ReadServerUrl(root, Text(root, "$self")) ?? fallbackBaseUrl;

    /// <summary>
    /// The base URL the <c>servers</c> entry of <paramref name="owner"/> names, resolved the way the
    /// document's root entry is: variables substituted, an http(s) URL taken as it stands and a
    /// relative one resolved against <paramref name="relativeTo"/>. Null when the owner writes no
    /// usable entry.
    /// </summary>
    private static string? ReadServerUrl(JsonElement owner, string? relativeTo)
    {
        if (owner.ValueKind != JsonValueKind.Object ||
            !owner.TryGetProperty("servers", out var servers) ||
            servers.ValueKind != JsonValueKind.Array ||
            servers.GetArrayLength() == 0 ||
            servers[0].ValueKind != JsonValueKind.Object ||
            !servers[0].TryGetProperty("url", out var value) ||
            value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { } url ||
            string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        return ResolveServerUrl(url, servers[0], relativeTo);
    }

    private static string? ResolveServerUrl(string url, JsonElement server, string? relativeTo)
    {
        url = SubstituteServerVariables(url, server);

        // A variable with no string default leaves a hole no caller can fill.
        if (url.IndexOf('{') >= 0 || url.IndexOf('}') >= 0)
        {
            return null;
        }

        // The client sends HTTP, so only http and https are usable: anything else, including the
        // file:// URI Windows parses "//host/path" into, is resolved like a relative reference.
        if (IsHttpUrl(url))
        {
            return AsBaseUrl(url);
        }

        // A relative server URL is resolved against the document's base URI: $self for the root
        // entry, the document's own base URL for a path or operation entry.
        if (relativeTo is not null &&
            Uri.TryCreate(relativeTo, UriKind.Absolute, out var documentUri) &&
            Uri.TryCreate(documentUri, url, out var resolved) &&
            IsHttp(resolved))
        {
            return AsBaseUrl(resolved.ToString());
        }

        return null;
    }

    /// <summary>
    /// The base URL a caller can combine with an operation path: the trailing slash belongs to the
    /// path, and a query or fragment has nowhere to go once a path is appended, so both are dropped.
    /// </summary>
    private static string AsBaseUrl(string url)
    {
        var cut = url.IndexOfAny('?', '#');
        var path = cut < 0 ? url : url[..cut];
        return path.EndsWith('/') ? path : path + "/";
    }

    internal static bool IsHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var absolute) && IsHttp(absolute);

    internal static bool IsHttp(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;

    internal static string SubstituteServerVariables(string url, JsonElement server)
    {
        if (!server.TryGetProperty("variables", out var variables) ||
            variables.ValueKind != JsonValueKind.Object)
        {
            return url;
        }

        foreach (var variable in variables.EnumerateObject())
        {
            if (variable.Value.ValueKind == JsonValueKind.Object &&
                variable.Value.TryGetProperty("default", out var fallback) &&
                fallback.ValueKind == JsonValueKind.String &&
                fallback.GetString() is { } replacement)
            {
                url = url.Replace("{" + variable.Name + "}", replacement, StringComparison.Ordinal);
            }
        }

        return url;
    }

    private static SchemaInfo ReadSchema(string name, JsonElement value)
    {
        var required = new HashSet<string>(StringComparer.Ordinal);
        var properties = new List<PropertyInfo>();
        string? baseReference = null;
        var extraBaseReferences = new List<string>();

        // From 3.1 on a boolean schema (true/false) is a schema in its own right, and neither value
        // names a member a class could hold: `true` admits every JSON value and `false` admits
        // none. A class written for either would be empty, so the reference is typed as raw JSON
        // the way a property holding the same boolean already is (SpecLint warns about `false`).
        if (value.ValueKind != JsonValueKind.Object)
        {
            return new SchemaInfo { Name = name, Shape = value, IsScalarRoot = true };
        }

        ReadRequired(value, required);
        ReadProperties(value, required, properties);

        // 3.1 allows $ref beside other keywords; 3.0 required wrapping it in allOf.
        if (value.TryGetProperty("$ref", out var ownReference) &&
            ownReference.ValueKind == JsonValueKind.String &&
            ownReference.GetString() is { } ownTarget)
        {
            baseReference = ownTarget;
        }

        if (value.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            var parts = new AllOfParts(extraBaseReferences, required, properties)
            {
                BaseReference = baseReference,
            };
            foreach (var part in allOf.EnumerateArray())
            {
                ReadAllOfPart(part, parts);
            }

            baseReference = parts.BaseReference;
        }

        string? discriminatorProperty = null;
        var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
        if (value.TryGetProperty("discriminator", out var discriminator) &&
            discriminator.ValueKind == JsonValueKind.Object)
        {
            if (discriminator.TryGetProperty("propertyName", out var propertyName) &&
                propertyName.ValueKind == JsonValueKind.String)
            {
                discriminatorProperty = propertyName.GetString();
            }

            if (discriminator.TryGetProperty("mapping", out var entries) &&
                entries.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in entries.EnumerateObject())
                {
                    if (entry.Value.ValueKind == JsonValueKind.String &&
                        entry.Value.GetString() is { } target)
                    {
                        // The target stays the pointer it was written as: a $defs member becomes
                        // a model under a name of its own, so the name is settled once every
                        // model is registered (ResolvePointers).
                        mapping[entry.Name] = target;
                    }
                }
            }
        }

        var isUnion = SchemaTypes.IsUnion(value);

        // A root that declares one scalar shape carries no member a class could hold, and a JSON
        // string cannot deserialize into an empty class; a root enum with no type is just as
        // scalar, and a root `const` names one value of the kind it holds.
        //
        // A map is the same case for another shape: `patternProperties` or `additionalProperties`
        // names its members, so a class with no property would drop every one of them on the way
        // in and out.
        var scalarName = SchemaTypes.Name(value);
        var mapKeyword = value.TryGetProperty("patternProperties", out var patterns) &&
                patterns.ValueKind == JsonValueKind.Object &&
                patterns.EnumerateObject().Any() ||
            value.TryGetProperty("additionalProperties", out var additional) &&
                (additional.ValueKind == JsonValueKind.Object || additional.ValueKind == JsonValueKind.True);
        var mapRoot = properties.Count == 0 &&
            baseReference is null &&
            extraBaseReferences.Count == 0 &&
            discriminatorProperty is null &&
            !isUnion &&
            scalarName is null or "object" &&
            mapKeyword;
        var scalarRoot = mapRoot ||
            (properties.Count == 0 &&
                baseReference is null &&
                extraBaseReferences.Count == 0 &&
                discriminatorProperty is null &&
                !isUnion &&
                (scalarName is "string" or "integer" or "number" or "boolean" or "array" ||
                    (scalarName is null &&
                        (value.TryGetProperty("const", out _) ||
                            (value.TryGetProperty("enum", out var rootEnum) &&
                                rootEnum.ValueKind == JsonValueKind.Array)))));

        // A `prefixItems` list types each position of the array, so the root becomes a positional
        // record: typed as one element type (or raw JSON) it would lose every position but the tail.
        // A document may leave the type to the keyword, which only an array accepts.
        var tupleRoot = scalarName is null or "array" &&
            properties.Count == 0 &&
            baseReference is null &&
            extraBaseReferences.Count == 0 &&
            discriminatorProperty is null &&
            !isUnion &&
            value.TryGetProperty("prefixItems", out var prefix) &&
            prefix.ValueKind == JsonValueKind.Array &&
            prefix.GetArrayLength() > 0;

        return new SchemaInfo
        {
            Name = name,
            Title = Text(value, "title"),
            IsUnion = isUnion,
            IsScalarRoot = scalarRoot && !tupleRoot,
            IsTuple = tupleRoot,
            ReadOnly = value.TryGetProperty("readOnly", out var readOnly) &&
                readOnly.ValueKind == JsonValueKind.True,
            WriteOnly = value.TryGetProperty("writeOnly", out var writeOnly) &&
                writeOnly.ValueKind == JsonValueKind.True,
            Deprecated = value.TryGetProperty("deprecated", out var deprecated) &&
                deprecated.ValueKind == JsonValueKind.True,
            Shape = value,
            Description = Text(value, "description"),
            // Settled by ResolvePointers once every model is registered: a reference's tail is
            // not a model name when it names another document's schema.
            BaseName = null,
            BaseReference = baseReference,
            ExtraBaseReferences = extraBaseReferences,
            DiscriminatorProperty = discriminatorProperty,
            Properties = properties,
            Required = required,
            DiscriminatorMapping = mapping,
        };
    }

    /// <summary>
    /// The parts one <c>allOf</c> walk fills: the reference the first part names, the further bases
    /// beside it, and the required names and properties every part contributes.
    /// </summary>
    private sealed class AllOfParts(
        List<string> extraBaseReferences,
        HashSet<string> required,
        List<PropertyInfo> properties)
    {
        /// <summary>The base the schema extends, which the first part carrying a <c>$ref</c> names.</summary>
        public string? BaseReference { get; set; }

        public List<string> ExtraBaseReferences { get; } = extraBaseReferences;

        public HashSet<string> Required { get; } = required;

        public List<PropertyInfo> Properties { get; } = properties;
    }

    /// <summary>
    /// Reads one <c>allOf</c> part as a schema in its own right: its keywords apply alongside the
    /// reference it carries, and a part composed by an <c>allOf</c> of its own contributes that
    /// base too, which is the shape the <c>$ref</c>-sibling wrap produces.
    /// </summary>
    private static void ReadAllOfPart(JsonElement part, AllOfParts parts)
    {
        if (part.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        ReadRequired(part, parts.Required);
        ReadProperties(part, parts.Required, parts.Properties);

        if (part.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String &&
            reference.GetString() is { } composed)
        {
            if (parts.BaseReference is null)
            {
                parts.BaseReference = composed;
            }
            else if (composed != parts.BaseReference && !parts.ExtraBaseReferences.Contains(composed))
            {
                parts.ExtraBaseReferences.Add(composed);
            }
        }

        if (part.TryGetProperty("allOf", out var nested) && nested.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in nested.EnumerateArray())
            {
                ReadAllOfPart(entry, parts);
            }
        }
    }

    /// <summary>
    /// Copies the properties of every further <c>allOf</c> base into the schema that extended it,
    /// because C# has single inheritance. The walk runs on the schemas as they were read: a base's
    /// own properties are copied once, and a name the schema already holds keeps its own copy.
    /// </summary>
    private static void InheritExtraBaseProperties(Draft draft)
    {
        foreach (var schema in draft.Schemas.ToList())
        {
            if (schema.ExtraBaseReferences.Count == 0)
            {
                continue;
            }

            var inherited = new List<PropertyInfo>();
            foreach (var reference in schema.ExtraBaseReferences)
            {
                CopyExtraBaseProperties(
                    draft,
                    schema.Properties,
                    reference,
                    inherited,
                    new HashSet<string>(StringComparer.Ordinal));
            }

            if (inherited.Count > 0)
            {
                draft.Replace(schema with { Properties = [.. schema.Properties, .. inherited] });
            }
        }
    }

    private static void CopyExtraBaseProperties(
        Draft draft,
        IReadOnlyList<PropertyInfo> own,
        string reference,
        List<PropertyInfo> inherited,
        HashSet<string> visited)
    {
        // The reference itself keys the walk: two $defs members can share a name, so the tail
        // alone would stop a copy that names a different schema.
        if (!visited.Add(reference))
        {
            return;
        }

        // The lookup a type position makes, so a further base that names no component schema is
        // reported as untyped instead of dropping the properties it asked to inherit.
        if (draft.SchemaOf(reference) is not { } source)
        {
            draft.Untyped.Add(reference);
            return;
        }

        if (source.BaseReference is not null)
        {
            CopyExtraBaseProperties(draft, own, source.BaseReference, inherited, visited);
        }

        foreach (var further in source.ExtraBaseReferences)
        {
            CopyExtraBaseProperties(draft, own, further, inherited, visited);
        }

        foreach (var property in source.Properties)
        {
            if (own.Any(existing => existing.JsonName == property.JsonName) ||
                inherited.Any(existing => existing.JsonName == property.JsonName))
            {
                continue;
            }

            inherited.Add(property);
        }
    }

    private static void ReadPath(Draft draft, string path, JsonElement item, JsonElement root)
    {
        item = ResolvePathItem(item, root);
        if (item.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        ReadVerbs(
            path,
            item,
            root,
            draft.DefaultBaseUrl,
            draft.Operations,
            $"#/paths/{Pointer(path)}",
            followed: null);
    }

    /// <summary>
    /// Reads the document's root <c>webhooks</c> map. A webhook is a path item the server sends to,
    /// written under a name the document chooses rather than a URL, so each verb it declares is read
    /// into the webhook's own list — with its parameters, body and responses — and the name is the
    /// path it is known by. They stay out of <c>draft.Operations</c>: a webhook is received rather
    /// than called, so it names no client method. A key whose value is not an object contributes
    /// nothing; lint names the shapes that cannot be read.
    /// </summary>
    private static void ReadWebhooks(Draft draft, JsonElement root)
    {
        if (!root.TryGetProperty("webhooks", out var webhooks) ||
            webhooks.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var followed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in webhooks.EnumerateObject())
        {
            if (entry.Name.StartsWith("x-", StringComparison.Ordinal) || !Follow(entry.Value, followed))
            {
                continue;
            }

            var item = ResolvePathItem(entry.Value, root);
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var operations = new List<OperationInfo>();
            ReadVerbs(
                entry.Name,
                item,
                root,
                draft.DefaultBaseUrl,
                operations,
                $"#/webhooks/{Pointer(entry.Name)}",
                followed);

            foreach (var operation in operations)
            {
                draft.Webhooks.Add(new WebhookInfo { Name = entry.Name, Operation = operation });
            }
        }
    }

    /// <summary>
    /// Reads every verb a path item declares into the list its operations belong to: the document's
    /// own for a path, a webhook's private one for a delivery. <paramref name="pointer"/> reaches
    /// the path item itself, so each operation's location is the JSON pointer the document writes
    /// and a body registered for it is keyed at the position the document used.
    /// </summary>
    private static void ReadVerbs(
        string path,
        JsonElement item,
        JsonElement root,
        string? documentBaseUrl,
        List<OperationInfo> operations,
        string pointer,
        HashSet<string>? followed)
    {
        var pathLevel = ReadParameters(item, root);
        var description = Text(item, "description");

        foreach (var entry in item.EnumerateObject())
        {
            if (Verbs.Contains(entry.Name))
            {
                var verb = entry.Name.ToLowerInvariant();
                ReadOperation(new OperationRead
                {
                    Operations = operations,
                    Operation = entry.Value,
                    Verb = verb,
                    Path = path,
                    PathLevel = pathLevel,
                    PathDescription = description,
                    PathItem = item,
                    DocumentBaseUrl = documentBaseUrl,
                    Root = root,
                    Location = $"{pointer}/{verb}",
                    Followed = followed,
                });
            }
        }

        // 3.2 lets a path item carry methods that have no fixed field. The key is the method as
        // it is sent, so "COPY" stays "COPY" instead of being lowercased.
        if (item.TryGetProperty("additionalOperations", out var additional) &&
            additional.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in additional.EnumerateObject())
            {
                if (!Verbs.Contains(entry.Name))
                {
                    ReadOperation(new OperationRead
                    {
                        Operations = operations,
                        Operation = entry.Value,
                        Verb = entry.Name,
                        Path = path,
                        PathLevel = pathLevel,
                        PathDescription = description,
                        PathItem = item,
                        DocumentBaseUrl = documentBaseUrl,
                        Root = root,
                        Location = $"{pointer}/{entry.Name}",
                        Followed = followed,
                    });
                }
            }
        }
    }

    /// <summary>
    /// Reads one operation into the list it names, which is the document's own for a path item and a
    /// callback's private one otherwise. Its <see cref="OperationRead.Location"/> is the JSON pointer
    /// that reaches the operation object, so a schema written inside a callback registers under the
    /// pointer the document itself writes; a path item supplies none and the pointer is read from
    /// its path and verb.
    /// </summary>
    private static void ReadOperation(OperationRead read)
    {
        if (read.Operation.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var basePointer = read.Location ?? $"#/paths/{Pointer(read.Path)}/{read.Verb}";
        var merged = Merge(read.PathLevel, ReadParameters(read.Operation, read.Root));
        var model = new OperationInfo
        {
            Path = read.Path,
            Verb = read.Verb,
            OperationId = Text(read.Operation, "operationId"),
            // Kept as the document writes it; the emitter escapes and caps it once when it writes the
            // comment, so an entity in the summary is not escaped twice.
            Summary = Text(read.Operation, "summary") ??
                Text(read.Operation, "description") ??
                read.PathDescription,
            ExternalDocs = SpecExternalDocs.Url(read.Operation),
            BaseUrl = ReadOperationBaseUrl(read),
            Deprecated = read.Operation.TryGetProperty("deprecated", out var deprecated) &&
                deprecated.ValueKind == JsonValueKind.True,
            Tags = ReadTags(read.Operation),
            PathParameters = ReadPathParameters(read.Path, merged),
            QueryParameters = [.. merged.Where(static p => p.In == "query")],
            HeaderParameters = [.. merged.Where(static p => p.In == "header" && !IsReservedHeader(p.Name))],
            CookieParameters = [.. merged.Where(static p => p.In == "cookie")],
            QueryStringParameter = merged.FirstOrDefault(static p => p.In == "querystring"),
            Body = ReadBody(read.Operation, read.Root, $"{basePointer}/requestBody"),
            Response = ReadResponse(read.Operation, read.Root, basePointer),
            Problem = ReadProblem(read.Operation, read.Root, basePointer),
            Security = ReadSecurity(read.Operation, read.Root),
            Callbacks = ReadCallbacks(read, basePointer),
        };

        read.Operations.Add(model);
    }

    /// <summary>
    /// The base URL the operation sends to: its own <c>servers</c> entry when it writes a usable
    /// one, its path item's when it does not, and null when neither does. A path or operation entry
    /// is resolved against the document's own base URL, which the entry overrides rather than
    /// inherits.
    /// </summary>
    private static string? ReadOperationBaseUrl(OperationRead read) =>
        ReadServerUrl(read.Operation, read.DocumentBaseUrl) ??
        (read.PathItem.ValueKind == JsonValueKind.Object
            ? ReadServerUrl(read.PathItem, read.DocumentBaseUrl)
            : null);

    /// <summary>
    /// Reads an operation's <c>callbacks</c> map. Each callback is a map of runtime expressions to
    /// path items, and every path item is read as an operation of its own — with its own
    /// parameters, body and responses — so the payload the server delivers is typed like any other
    /// request body. A key below a callback whose value is not an object, or a callback written
    /// with no expression, contributes nothing; lint names the shapes that cannot be read.
    /// </summary>
    private static List<CallbackInfo> ReadCallbacks(OperationRead read, string basePointer)
    {
        var callbacks = new List<CallbackInfo>();
        if (!read.Operation.TryGetProperty("callbacks", out var map) ||
            map.ValueKind != JsonValueKind.Object)
        {
            return callbacks;
        }

        var followed = read.Followed ?? new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in map.EnumerateObject())
        {
            if (entry.Name.StartsWith("x-", StringComparison.Ordinal) || !Follow(entry.Value, followed))
            {
                continue;
            }

            var callback = Resolve(entry.Value, read.Root);
            if (callback.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var owner = $"{basePointer}/callbacks/{Pointer(entry.Name)}";
            foreach (var expression in callback.EnumerateObject())
            {
                if (expression.Name.StartsWith("x-", StringComparison.Ordinal))
                {
                    continue;
                }

                ReadCallbackDelivery(callbacks, entry.Name, expression.Name, expression.Value, read, owner, followed);
            }
        }

        return callbacks;
    }

    /// <summary>
    /// Reads one callback delivery: the path item a runtime expression names, read once per verb it
    /// declares. The expression is the operation's path, since that is the route the server sends
    /// to, and the pointer below it is the document's own so a model registered for the payload
    /// keeps the location a <c>$ref</c> beside it names.
    /// </summary>
    private static void ReadCallbackDelivery(
        List<CallbackInfo> callbacks,
        string name,
        string expression,
        JsonElement raw,
        OperationRead read,
        string owner,
        HashSet<string> followed)
    {
        if (!Follow(raw, followed))
        {
            return;
        }

        var item = ResolvePathItem(raw, read.Root);
        if (item.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var pathLevel = ReadParameters(item, read.Root);
        var description = Text(item, "description");
        var operations = new List<OperationInfo>();
        foreach (var entry in item.EnumerateObject())
        {
            if (!Verbs.Contains(entry.Name))
            {
                continue;
            }

            var verb = entry.Name.ToLowerInvariant();
            ReadOperation(new OperationRead
            {
                Operations = operations,
                Operation = entry.Value,
                Verb = verb,
                Path = expression,
                PathLevel = pathLevel,
                PathDescription = description,
                Root = read.Root,
                Location = $"{owner}/{Pointer(expression)}/{verb}",
                Followed = followed,
            });
        }

        foreach (var operation in operations)
        {
            callbacks.Add(new CallbackInfo { Name = name, Expression = expression, Operation = operation });
        }
    }

    /// <summary>The local <c>$ref</c> a node writes, when it writes one.</summary>
    private static string? ReferenceOf(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object &&
        node.TryGetProperty("$ref", out var reference) &&
        reference.ValueKind == JsonValueKind.String
            ? reference.GetString()
            : null;

    /// <summary>
    /// Records that a reference is being read, so a callback that reaches a shared callback through
    /// a chain returning to one already read stops there instead of nesting until the stack runs
    /// out. A node written in place carries no reference and is read wherever it appears, since
    /// structure cannot loop on its own.
    /// </summary>
    private static bool Follow(JsonElement node, HashSet<string> followed) =>
        ReferenceOf(node) is not { } reference || followed.Add(reference);

    /// <summary>
    /// The root <c>tags</c> array: each entry's name and the tag it names as its parent. A tag is
    /// free text, so an entry naming none is dropped, and an entry that is not an object — or writes
    /// <c>parent</c> as something other than a string — names no level. The standard leaves a
    /// duplicate name undefined, so the first entry keeps it.
    /// </summary>
    private static List<TagInfo> ReadTagHierarchy(JsonElement root)
    {
        if (!root.TryGetProperty("tags", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value
            .EnumerateArray()
            .Where(static entry => entry.ValueKind == JsonValueKind.Object)
            .Select(static entry => new TagInfo
            {
                Name = Text(entry, "name") ?? string.Empty,
                Parent = Text(entry, "parent") is { } parent && !string.IsNullOrWhiteSpace(parent)
                    ? parent
                    : null,
                ExternalDocs = SpecExternalDocs.Url(entry),
            })
            .Where(static tag => !string.IsNullOrWhiteSpace(tag.Name))
            .GroupBy(static tag => tag.Name, StringComparer.Ordinal)
            .Select(static group => group.First())
            .OrderBy(static tag => tag.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Fills in the documentation URL an operation reads from a tag. The operation's own URL is
    /// already settled, so only an operation that writes none takes the first URL its <c>tags</c>
    /// array names. The hierarchy is not followed: a child tag does not inherit its parent's link,
    /// because the operation names the tag it belongs to.
    /// </summary>
    private static void ApplyTagExternalDocs(Draft draft)
    {
        var urls = draft.Tags
            .Where(static tag => tag.ExternalDocs is not null)
            .ToDictionary(static tag => tag.Name, static tag => tag.ExternalDocs!, StringComparer.Ordinal);
        if (urls.Count == 0)
        {
            return;
        }

        for (var index = 0; index < draft.Operations.Count; index++)
        {
            var operation = draft.Operations[index];
            if (operation.ExternalDocs is not null)
            {
                continue;
            }

            var url = operation.Tags
                .Select(tag => urls.GetValueOrDefault(tag))
                .FirstOrDefault(static value => value is not null);
            if (url is not null)
            {
                draft.Operations[index] = operation with { ExternalDocs = url };
            }
        }
    }

    /// <summary>
    /// The operation's tag names, in the order the document writes them. A tag is free text, so a
    /// blank one names no group; the standard leaves a malformed entry undefined and it is dropped.
    /// </summary>
    private static List<string> ReadTags(JsonElement operation)
    {
        var tags = new List<string>();
        if (!operation.TryGetProperty("tags", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return tags;
        }

        foreach (var entry in value.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String &&
                entry.GetString() is { } tag &&
                !string.IsNullOrWhiteSpace(tag))
            {
                tags.Add(tag);
            }
        }

        return tags;
    }

    /// <summary>
    /// The specification says these header parameters are ignored: the transport sets them.
    /// </summary>
    private static bool IsReservedHeader(string name) =>
        name.Equals("Accept", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Authorization", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Follows a Path Item Object's <c>$ref</c>. Local fields win over the referenced ones, which
    /// the specification leaves undefined; choosing the local value keeps the document's voice. A
    /// chain is as long as the document has distinct pointers, so the walk is bounded by a pointer
    /// it has already followed rather than by a hop count; lint reports both a cycle and a target
    /// that is not an object, so stopping there is a reporting step rather than a silent one.
    /// </summary>
    private static JsonElement ResolvePathItem(JsonElement item, JsonElement root)
    {
        var current = item;
        var followed = new HashSet<string>(StringComparer.Ordinal);
        while (
            current.ValueKind == JsonValueKind.Object &&
            current.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String &&
            reference.GetString() is { } pointer &&
            followed.Add(pointer) &&
            JsonPointers.Resolve(root, pointer) is { ValueKind: JsonValueKind.Object } target)
        {
            var merged = new JsonObject();
            foreach (var property in target.EnumerateObject())
            {
                merged[property.Name] = JsonNode.Parse(property.Value.GetRawText());
            }

            foreach (var property in current.EnumerateObject())
            {
                if (property.Name != "$ref")
                {
                    merged[property.Name] = JsonNode.Parse(property.Value.GetRawText());
                }
            }

            using var document = JsonDocument.Parse(merged.ToJsonString());
            current = document.RootElement.Clone();
        }

        return current;
    }

    private static List<ParameterInfo> ReadPathParameters(string path, List<ParameterInfo> merged)
    {
        var parameters = new List<ParameterInfo>();
        foreach (var name in RouteTemplate.Names(path))
        {
            var parameter = merged.FirstOrDefault(p => p.In == "path" && p.Name == name);
            parameters.Add(parameter ?? new ParameterInfo
            {
                Name = name,
                In = "path",
                Required = true,
                Schema = default,
                Style = "simple",
            });
        }

        return parameters;
    }

    private static List<ParameterInfo> ReadParameters(JsonElement owner, JsonElement root)
    {
        var parameters = new List<ParameterInfo>();
        if (owner.ValueKind != JsonValueKind.Object ||
            !owner.TryGetProperty("parameters", out var array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            return parameters;
        }

        foreach (var raw in array.EnumerateArray())
        {
            var entry = Resolve(raw, root);
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var name = Text(entry, "name");
            var location = Text(entry, "in");
            if (name is null || location is null)
            {
                continue;
            }

            JsonElement schema;
            string? contentType = null;
            if (entry.TryGetProperty("schema", out var declared))
            {
                schema = ResolveShape(declared, root);
            }
            else if (entry.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.Object)
            {
                var selected = SelectMedia(content, root);
                schema = selected is { } media ? ResolveShape(media.Schema, root) : default;
                contentType = selected?.MediaType;
            }
            else
            {
                schema = default;
            }

            var style = Text(entry, "style") ?? DefaultStyle(location);
            var explode = entry.TryGetProperty("explode", out var explodeValue) &&
                explodeValue.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? explodeValue.GetBoolean()
                    : style is "form" or "cookie";

            parameters.Add(new ParameterInfo
            {
                Name = name,
                In = location,
                Required = entry.TryGetProperty("required", out var required) &&
                    required.ValueKind == JsonValueKind.True,
                Schema = schema,
                Nullable = SchemaTypes.Nullable(schema),
                Description = Text(entry, "description"),
                Example = Examples.Of(entry, root) ?? Examples.Of(schema, root),
                ContentType = contentType,
                Style = style,
                Explode = explode,
                AllowReserved = entry.TryGetProperty("allowReserved", out var reserved) &&
                    reserved.ValueKind == JsonValueKind.True,
                AllowEmptyValue = entry.TryGetProperty("allowEmptyValue", out var emptyValue) &&
                    emptyValue.ValueKind == JsonValueKind.True,
            });
        }

        return parameters;
    }

    /// <summary>
    /// Follows a parameter schema's <c>$ref</c> — or the one the sibling wrap moved into
    /// <c>allOf[0]</c> — to the schema it names: a component schema or a registered <c>$defs</c>
    /// member. A parameter is typed, defaulted and serialized from its schema's shape and never
    /// from a type name, so the target is what matters here; unlike a property, a schema ref does
    /// not become a type name. A reference to anything else stays as written, so the emitter can
    /// carry the value as <c>JsonElement</c> — reported when the reference names nothing at all,
    /// and silent when it names a union, which no class can represent either.
    /// </summary>
    private static JsonElement ResolveShape(JsonElement schema, JsonElement root)
    {
        for (var depth = 0; depth < 8; depth++)
        {
            if (schema.ValueKind != JsonValueKind.Object ||
                SchemaTypes.Reference(schema) is not { } pointer ||
                !IsSchemaPointer(pointer) ||
                JsonPointers.Resolve(root, pointer) is not { } target ||
                SchemaTypes.IsUnion(target))
            {
                return schema;
            }

            schema = target;
        }

        return schema;
    }

    /// <summary>
    /// True for a pointer that names a schema rather than another OpenAPI object: a component
    /// schema, or a member of a <c>$defs</c> container the loader registered as a model. A pointer
    /// to a parameter, a response or a body is left as written, so a wrong-kind reference is
    /// carried as raw JSON instead of being typed as the object it names.
    /// </summary>
    private static bool IsSchemaPointer(string pointer) =>
        pointer.StartsWith("#/components/schemas/", StringComparison.Ordinal) ||
        pointer.StartsWith("#/$defs/", StringComparison.Ordinal) ||
        pointer.StartsWith("#/definitions/", StringComparison.Ordinal) ||
        pointer.Contains("/$defs/", StringComparison.Ordinal) ||
        pointer.Contains("/definitions/", StringComparison.Ordinal);

    /// <summary>
    /// Follows a local <c>$ref</c> such as <c>#/components/parameters/Page</c>. Only the positions
    /// whose contents are inlined — parameters, request bodies and responses — go through here;
    /// schema refs must stay refs, because they become the generated type names.
    /// </summary>
    private static JsonElement Resolve(JsonElement element, JsonElement root)
    {
        for (var depth = 0; depth < 8; depth++)
        {
            if (element.ValueKind != JsonValueKind.Object ||
                !element.TryGetProperty("$ref", out var reference) ||
                reference.ValueKind != JsonValueKind.String ||
                reference.GetString() is not { } pointer ||
                JsonPointers.Resolve(root, pointer) is not { } target)
            {
                return element;
            }

            element = target;
        }

        return element;
    }

    private static List<ParameterInfo> Merge(List<ParameterInfo> first, List<ParameterInfo> second)
    {
        var merged = new List<ParameterInfo>(first);
        foreach (var parameter in second)
        {
            var index = merged.FindIndex(p => p.In == parameter.In && p.Name == parameter.Name);
            if (index >= 0)
            {
                merged[index] = parameter;
            }
            else
            {
                merged.Add(parameter);
            }
        }

        return merged;
    }

    /// <summary>
    /// Reads the operation's <c>requestBody</c>. <paramref name="owner"/> is the pointer to the
    /// operation's <c>requestBody</c> itself, so a body read inside a callback registers its schema
    /// where the document writes it rather than under a path it has no part in.
    /// </summary>
    private static BodyInfo? ReadBody(JsonElement operation, JsonElement root, string owner)
    {
        if (!operation.TryGetProperty("requestBody", out var rawBody))
        {
            return null;
        }

        var requestBody = Resolve(rawBody, root);
        if (requestBody.ValueKind != JsonValueKind.Object ||
            !requestBody.TryGetProperty("content", out var content) ||
            content.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (SelectMedia(content, root) is not { } selected)
        {
            return null;
        }

        // The pointer is what a $ref into the document writes, so a $defs container beside the
        // schema is registered where the document looks for it. A pointer the node did not come
        // from — a remote file, say — is left unset rather than guessed. A sequential media type
        // writes its entry schema under `itemSchema`, so the pointer names that keyword instead.
        var bodyOwner = rawBody.ValueKind == JsonValueKind.Object &&
            rawBody.TryGetProperty("$ref", out var bodyReference) &&
            bodyReference.ValueKind == JsonValueKind.String
                ? bodyReference.GetString()
                : owner;
        var schemaKeyword = selected.Schema.ValueKind == JsonValueKind.Undefined &&
            selected.ItemSchema.ValueKind != JsonValueKind.Undefined
                ? "itemSchema"
                : "schema";
        var pointer = bodyOwner is null || !bodyOwner.StartsWith('#')
            ? null
            : $"{bodyOwner}/content/{Pointer(selected.MediaType)}/{schemaKeyword}";

        return new BodyInfo
        {
            ContentType = selected.MediaType,
            ContentTypes = content.EnumerateObject().Select(static media => media.Name).ToList(),
            Required = requestBody.TryGetProperty("required", out var required) &&
                required.ValueKind == JsonValueKind.True,
            Schema = selected.Schema,
            ItemSchema = selected.ItemSchema,
            Encoding = selected.Encoding,
            PrefixEncoding = selected.PrefixEncoding,
            ItemEncoding = selected.ItemEncoding,
            Example = selected.Example,
            SchemaPointer = pointer,
        };
    }

    private static ResponseInfo ReadResponse(
        JsonElement operation,
        JsonElement root,
        string basePointer)
    {
        if (!operation.TryGetProperty("responses", out var responses) ||
            responses.ValueKind != JsonValueKind.Object)
        {
            return ResponseInfo.None;
        }

        JsonElement? exact = null;
        var exactCode = int.MaxValue;
        string? exactName = null;
        JsonElement? range = null;
        string? rangeName = null;
        JsonElement? fallback = null;

        foreach (var entry in responses.EnumerateObject())
        {
            if (entry.Name == ResponseStatus.Default)
            {
                fallback = entry.Value;
            }
            else if (ResponseStatus.SuccessCode(entry.Name) is { } code)
            {
                if (code < exactCode)
                {
                    exactCode = code;
                    exact = entry.Value;
                    exactName = entry.Name;
                }
            }
            else if (ResponseStatus.IsSuccessRange(entry.Name))
            {
                range = entry.Value;
                rangeName = entry.Name;
            }
        }

        JsonElement? selectedNode = null;
        string? selectedName = null;
        if (exact is not null)
        {
            selectedNode = exact;
            selectedName = exactName;
        }
        else if (range is not null)
        {
            selectedNode = range;
            selectedName = rangeName;
        }
        else if (fallback is not null)
        {
            selectedNode = fallback;
            selectedName = ResponseStatus.Default;
        }

        if (selectedNode is not { } raw)
        {
            return ResponseInfo.None;
        }

        var response = Resolve(raw, root);
        if (response.ValueKind != JsonValueKind.Object)
        {
            return ResponseInfo.None;
        }

        // A header the selected response declares reaches the caller, whether or not the response
        // carries a body; each one keeps the schema that types its value.
        var headers = ReadHeaders(response, root);

        // A link names a follow-up call rather than a payload, so it is read beside the headers: the
        // emitter turns it into the route the caller follows.
        var links = ReadLinks(response, root);

        // The prose the document writes for the selected status: a response's own description is
        // what the method's returns tag says when it carries one.
        var description = Text(response, "description");

        if (!response.TryGetProperty("content", out var content) ||
            content.ValueKind != JsonValueKind.Object)
        {
            return new ResponseInfo { Headers = headers, Links = links, Description = description };
        }

        return SelectMedia(content, root) is { } media
            ? new ResponseInfo
            {
                HasContent = true,
                Schema = media.Schema.ValueKind == JsonValueKind.Undefined ? null : media.Schema,
                ContentType = media.MediaType,
                Headers = headers,
                Links = links,
                Description = description,
                SchemaPointer = ResponsePointer(raw, basePointer, selectedName, media.MediaType),
            }
            : new ResponseInfo { Headers = headers, Links = links, Description = description };
    }

    /// <summary>
    /// The <c>application/problem+json</c> body the operation's responses declare, read apart from
    /// the selected response: a document writes that body on the 4xx or 5xx the method fails with,
    /// which <see cref="ReadResponse"/> never selects, and the runtime still reads it when the
    /// server fails. The first response that declares one wins in document order, so a document that
    /// repeats the same schema on several statuses names it once; a response without a schema, or
    /// one whose media type is not a problem document, contributes nothing.
    /// </summary>
    private static ProblemInfo? ReadProblem(JsonElement operation, JsonElement root, string basePointer)
    {
        if (!operation.TryGetProperty("responses", out var responses) ||
            responses.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var entry in responses.EnumerateObject())
        {
            var response = Resolve(entry.Value, root);
            if (response.ValueKind != JsonValueKind.Object ||
                !response.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (var media in content.EnumerateObject())
            {
                if (!MediaTypes.IsProblem(media.Name))
                {
                    continue;
                }

                var body = Resolve(media.Value, root);
                if (body.ValueKind != JsonValueKind.Object ||
                    !body.TryGetProperty("schema", out var schema) ||
                    schema.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                // The schema is kept as written, so a $ref names the component class it points at
                // rather than the shape behind it; an inline object is registered where it sits.
                return new ProblemInfo
                {
                    Schema = schema,
                    SchemaPointer = ResponsePointer(entry.Value, basePointer, entry.Name, media.Name),
                };
            }
        }

        return null;
    }

    /// <summary>
    /// The headers the selected response declares, in document order. A header written as a
    /// <c>$ref</c> into <c>components.headers</c> is read as the header object it names, so a shared
    /// header is typed from its own schema rather than left as the wire string.
    /// </summary>
    private static List<HeaderInfo> ReadHeaders(JsonElement response, JsonElement root)
    {
        var headers = new List<HeaderInfo>();
        if (!response.TryGetProperty("headers", out var map) || map.ValueKind != JsonValueKind.Object)
        {
            return headers;
        }

        foreach (var entry in map.EnumerateObject())
        {
            var header = Resolve(entry.Value, root);
            if (header.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            JsonElement schema;
            var serialized = false;
            if (header.TryGetProperty("schema", out var declared))
            {
                schema = ResolveShape(declared, root);
            }
            else if (header.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.Object &&
                SelectMedia(content, root) is { } media)
            {
                // A header declared with content carries a representation of the whole value, so the
                // schema is the media type's own and only a JSON one is read as JSON.
                schema = ResolveShape(media.Schema, root);
                serialized = MediaTypes.IsJson(media.MediaType);
            }
            else
            {
                schema = default;
            }

            headers.Add(new HeaderInfo
            {
                Name = entry.Name,
                Schema = schema,
                Serialized = serialized,
                Required = header.TryGetProperty("required", out var required) &&
                    required.ValueKind == JsonValueKind.True,
                Description = Text(header, "description"),
            });
        }

        return headers;
    }

    /// <summary>
    /// The links the selected response declares, in document order. A link written as a
    /// <c>$ref</c> into <c>components.links</c> is read as the link object it names, so a shared link
    /// is read the way an inline one is.
    /// </summary>
    private static List<LinkInfo> ReadLinks(JsonElement response, JsonElement root)
    {
        var links = new List<LinkInfo>();
        if (!response.TryGetProperty("links", out var map) || map.ValueKind != JsonValueKind.Object)
        {
            return links;
        }

        foreach (var entry in map.EnumerateObject())
        {
            var link = Resolve(entry.Value, root);
            if (link.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            links.Add(new LinkInfo
            {
                Name = entry.Name,
                OperationId = Text(link, "operationId"),
                OperationRef = Text(link, "operationRef"),
                Parameters = ReadLinkParameters(link),
                RequestBody = Expression(link, "requestBody"),
                Description = Text(link, "description"),
            });
        }

        return links;
    }

    /// <summary>
    /// The parameters a link supplies, in document order: each keeps the name the target operation
    /// declares and the expression or value the document writes for it.
    /// </summary>
    private static List<LinkParameterInfo> ReadLinkParameters(JsonElement link)
    {
        var parameters = new List<LinkParameterInfo>();
        if (!link.TryGetProperty("parameters", out var map) || map.ValueKind != JsonValueKind.Object)
        {
            return parameters;
        }

        foreach (var entry in map.EnumerateObject())
        {
            parameters.Add(new LinkParameterInfo { Name = entry.Name, Value = Expression(entry.Value) });
        }

        return parameters;
    }

    /// <summary>
    /// The text a link carries for one value: a runtime expression or literal written as a string, or
    /// the JSON text of a value written another way, so a constant can hold either.
    /// </summary>
    private static string Expression(JsonElement value) =>
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : value.GetRawText();

    /// <summary>The text a link carries under one name, or <see langword="null"/> when it writes none.</summary>
    private static string? Expression(JsonElement link, string name) =>
        link.TryGetProperty(name, out var value) ? Expression(value) : null;

    /// <summary>
    /// The pointer the selected response schema is written at: through the response object's own
    /// <c>$ref</c> when it has one, otherwise down the operation's <c>responses</c> map.
    /// </summary>
    private static string? ResponsePointer(
        JsonElement raw,
        string basePointer,
        string? code,
        string mediaType)
    {
        var owner = raw.ValueKind == JsonValueKind.Object &&
            raw.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String
                ? reference.GetString()
                : code is null ? null : $"{basePointer}/responses/{Pointer(code)}";
        return owner is null || !owner.StartsWith('#')
            ? null
            : $"{owner}/content/{Pointer(mediaType)}/schema";
    }

    /// <summary>
    /// The representation a content map offers: the media type, the schema of the whole value or of
    /// one entry of a sequence, the encodings that describe a sequence's entries, and its example.
    /// </summary>
    private sealed record MediaSelection(
        string MediaType,
        JsonElement Schema,
        JsonElement ItemSchema,
        JsonElement Encoding,
        JsonElement PrefixEncoding,
        JsonElement ItemEncoding,
        string? Example);

    /// <summary>
    /// Picks the representation to read when a content map offers several. JSON wins, then the
    /// structured suffix, a wildcard, form data, multipart, text and binary.
    /// </summary>
    private static MediaSelection? SelectMedia(
        JsonElement content,
        JsonElement root)
    {
        var entries = new List<(string MediaType, MediaPreference Rank, bool HasSchema, MediaSelection Selected)>();
        foreach (var property in content.EnumerateObject())
        {
            var media = Resolve(property.Value, root);
            if (media.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            // A sequential representation declares the schema of one entry in `itemSchema` instead
            // of the schema of the whole value in `schema`, so either one makes it the richer choice.
            var schema = media.TryGetProperty("schema", out var declared) ? declared : default;
            var itemSchema = media.TryGetProperty("itemSchema", out var declaredItem) ? declaredItem : default;
            entries.Add((
                property.Name,
                MediaTypes.Rank(property.Name),
                schema.ValueKind != JsonValueKind.Undefined ||
                    itemSchema.ValueKind != JsonValueKind.Undefined,
                new MediaSelection(
                    property.Name,
                    schema,
                    itemSchema,
                    media.TryGetProperty("encoding", out var encoding) ? encoding : default,
                    media.TryGetProperty("prefixEncoding", out var prefix) ? prefix : default,
                    media.TryGetProperty("itemEncoding", out var item) ? item : default,
                    Examples.Of(media, root))));
        }

        if (entries.Count == 0)
        {
            return null;
        }

        var ranked = entries
            .OrderBy(static entry => entry.Rank)
            .ThenBy(static entry => entry.MediaType, StringComparer.Ordinal)
            .ToList();

        // A media type with no schema still describes a representation, but one with a schema
        // says more; keep the schema when any representation has one.
        var chosen = ranked.FirstOrDefault(static entry => entry.HasSchema);
        if (chosen.MediaType is null)
        {
            chosen = ranked[0];
        }

        return chosen.Selected;
    }

    private static string DefaultStyle(string location) => location switch
    {
        "query" => "form",
        "cookie" => "form",
        _ => "simple",
    };

    private static void ReadRequired(JsonElement owner, HashSet<string> required)
    {
        if (owner.ValueKind != JsonValueKind.Object ||
            !owner.TryGetProperty("required", out var array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { } name)
            {
                required.Add(name);
            }
        }
    }

    private static void ReadProperties(JsonElement owner, HashSet<string> required, List<PropertyInfo> target)
    {
        if (owner.ValueKind != JsonValueKind.Object ||
            !owner.TryGetProperty("properties", out var properties) ||
            properties.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var entry in properties.EnumerateObject())
        {
            var schema = entry.Value;
            var isObject = schema.ValueKind == JsonValueKind.Object;
            target.Add(new PropertyInfo
            {
                JsonName = entry.Name,
                Schema = schema,
                Required = required.Contains(entry.Name),
                ReadOnly = isObject && schema.TryGetProperty("readOnly", out var readOnly) &&
                    readOnly.ValueKind == JsonValueKind.True,
                WriteOnly = isObject && schema.TryGetProperty("writeOnly", out var writeOnly) &&
                    writeOnly.ValueKind == JsonValueKind.True,
                Deprecated = isObject && schema.TryGetProperty("deprecated", out var deprecated) &&
                    deprecated.ValueKind == JsonValueKind.True,
                Nullable = SchemaTypes.Nullable(schema),
                Description = isObject ? Text(schema, "description") : null,
            });
        }
    }

    private static string? Text(JsonElement owner, string property) =>
        owner.ValueKind == JsonValueKind.Object &&
        owner.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// One <c>components.securitySchemes</c> entry. The type keeps the document's spelling and is
    /// compared case-insensitively; the location is lowercased beside it. The name a scheme sends
    /// under keeps its case because a header or a query name is case-sensitive on the wire. The
    /// details the client never sends but a caller may need — an OAuth flow's endpoints and scopes,
    /// an OpenID Connect discovery document, a bearer format and a deprecation — are kept as the
    /// document states them.
    /// </summary>
    private static SecurityScheme ReadSecurityScheme(string name, JsonElement node) =>
        node.ValueKind == JsonValueKind.Object
            ? new SecurityScheme
            {
                Name = name,
                Type = Text(node, "type") ?? string.Empty,
                HttpScheme = Text(node, "scheme"),
                Location = Text(node, "in")?.ToLowerInvariant(),
                ParameterName = Text(node, "name"),
                BearerFormat = Text(node, "bearerFormat"),
                OpenIdConnectUrl = Text(node, "openIdConnectUrl"),
                Deprecated = node.TryGetProperty("deprecated", out var deprecated) &&
                    deprecated.ValueKind == JsonValueKind.True,
                Flows = ReadFlows(node),
            }
            : new SecurityScheme { Name = name, Type = string.Empty };

    /// <summary>
    /// The flows an <c>oauth2</c> scheme declares, each with the endpoints and scopes the document
    /// states. A member that is not an object is skipped, and so is a flow that states neither an
    /// endpoint nor a scope: there would be nothing for a caller to read.
    /// </summary>
    private static List<SecurityFlow> ReadFlows(JsonElement node) =>
        node.TryGetProperty("flows", out var flows) && flows.ValueKind == JsonValueKind.Object
            ? flows.EnumerateObject()
                .Where(static flow => flow.Value.ValueKind == JsonValueKind.Object)
                .Select(static flow => ReadFlow(flow.Name, flow.Value))
                .Where(static flow => flow.HasDetails)
                .ToList()
            : [];

    private static SecurityFlow ReadFlow(string name, JsonElement node) =>
        new()
        {
            Name = name,
            AuthorizationUrl = Text(node, "authorizationUrl"),
            DeviceAuthorizationUrl = Text(node, "deviceAuthorizationUrl"),
            TokenUrl = Text(node, "tokenUrl"),
            RefreshUrl = Text(node, "refreshUrl"),
            Scopes = ReadScopes(node),
        };

    private static List<SecurityScope> ReadScopes(JsonElement node) =>
        node.TryGetProperty("scopes", out var scopes) && scopes.ValueKind == JsonValueKind.Object
            ? scopes.EnumerateObject()
                .Select(static scope => new SecurityScope
                {
                    Name = scope.Name,
                    Description = scope.Value.ValueKind == JsonValueKind.String
                        ? scope.Value.GetString() ?? string.Empty
                        : string.Empty,
                })
                .ToList()
            : [];

    /// <summary>
    /// The security alternatives an operation accepts: its own <c>security</c> when it declares
    /// one, and the document's root <c>security</c> otherwise. An empty array — the way an
    /// operation opts out of the root requirement — parses as an empty list rather than falling
    /// back, and a value that is not an array is left to the lint and reads as no requirement here.
    /// </summary>
    private static List<SecurityRequirement> ReadSecurity(JsonElement operation, JsonElement root) =>
        ParseSecurity(operation) ?? ParseSecurity(root) ?? [];

    private static List<SecurityRequirement>? ParseSecurity(JsonElement owner)
    {
        if (!owner.TryGetProperty("security", out var security) ||
            security.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var alternatives = new List<SecurityRequirement>();
        foreach (var entry in security.EnumerateArray())
        {
            var schemes = entry.ValueKind == JsonValueKind.Object
                ? entry.EnumerateObject().Select(static scheme => scheme.Name).ToList()
                : [];
            alternatives.Add(new SecurityRequirement { Schemes = schemes });
        }

        return alternatives;
    }

    public static string RefName(string reference) => reference[(reference.LastIndexOf('/') + 1)..];

    /// <summary>
    /// The collections a load fills before it answers an immutable <see cref="Spec"/>: the schemas by
    /// name and by pointer, the operations, the webhooks the server delivers, and the references the
    /// load met that name no schema. It is the only mutable state a load keeps, and nothing outside
    /// this class ever sees it.
    /// </summary>
    private sealed class Draft
    {
        private readonly Dictionary<string, int> _positions = new(StringComparer.Ordinal);

        public Draft(JsonDocument document) => Document = document;

        public JsonDocument Document { get; }

        public string? DefaultBaseUrl { get; set; }

        public List<TagInfo> Tags { get; set; } = [];

        public List<SchemaInfo> Schemas { get; } = [];

        public List<OperationInfo> Operations { get; } = [];

        public List<WebhookInfo> Webhooks { get; } = [];

        public Dictionary<string, SchemaInfo> ByName { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, SchemaInfo> ByPointer { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, SecurityScheme> SecuritySchemes { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Untyped { get; } = new(StringComparer.Ordinal);

        public SchemaInfo? SchemaOf(string reference) =>
            SchemaIndex.Of(ByName, ByPointer, reference);

        public SchemaInfo Add(SchemaInfo schema, string? pointer = null)
        {
            var added = schema with { TypeName = TypeNameFor(schema) };
            _positions[added.Name] = Schemas.Count;
            Schemas.Add(added);
            ByName[added.Name] = added;
            if (pointer is not null)
            {
                ByPointer[pointer] = added;
            }

            return added;
        }

        /// <summary>
        /// The C# name a model is written under: the schema's own <c>title</c> when it writes one,
        /// repaired the way any other name is, and the name it is registered by otherwise. A title
        /// another model already holds is numbered, so two schemas cannot name one class.
        /// </summary>
        private string TypeNameFor(SchemaInfo schema)
        {
            var desired = TitleStem(schema.Shape) is { } title ? title : Naming.Pascal(schema.Name);
            var taken = new HashSet<string>(
                Schemas.Select(static registered => registered.TypeName),
                StringComparer.Ordinal);
            var candidate = desired;
            for (var suffix = 2; !taken.Add(candidate); suffix++)
            {
                candidate = desired + suffix.ToString(CultureInfo.InvariantCulture);
            }

            return candidate;
        }

        /// <summary>
        /// Puts a schema in place of the one registered under the same name. Every pointer that
        /// named it follows, so both indexes keep answering the one instance.
        /// </summary>
        public void Replace(SchemaInfo schema)
        {
            Schemas[_positions[schema.Name]] = schema;
            ByName[schema.Name] = schema;

            var name = schema.Name;
            foreach (var pointer in ByPointer
                .Where(entry => entry.Value.Name == name)
                .Select(static entry => entry.Key)
                .ToList())
            {
                ByPointer[pointer] = schema;
            }
        }

        /// <summary>
        /// The settled document: one canonical order for the schemas and their members, and the two
        /// indexes rebuilt over the very instances the list holds.
        /// </summary>
        public Spec Build()
        {
            var schemas = Schemas
                .OrderBy(static schema => schema.Name, StringComparer.Ordinal)
                .Select(static schema => schema with
                {
                    Properties =
                    [
                        .. schema.Properties.OrderBy(
                            static property => property.JsonName,
                            StringComparer.Ordinal),
                    ],
                    Children = [.. schema.Children.OrderBy(static child => child, StringComparer.Ordinal)],
                })
                .ToArray();
            var byName = schemas.ToDictionary(static schema => schema.Name, StringComparer.Ordinal);
            var byPointer = ByPointer.ToDictionary(
                static entry => entry.Key,
                entry => byName[entry.Value.Name],
                StringComparer.Ordinal);

            return new Spec
            {
                Document = Document,
                DefaultBaseUrl = DefaultBaseUrl,
                UntypedReferences = [.. Untyped.Order(StringComparer.Ordinal)],
                Schemas = schemas,
                ByName = byName,
                ByPointer = byPointer,
                SecuritySchemes = SecuritySchemes,
                Tags = [.. Tags],
                Operations = [.. Operations],
                Webhooks = [.. Webhooks],
            };
        }
    }
}