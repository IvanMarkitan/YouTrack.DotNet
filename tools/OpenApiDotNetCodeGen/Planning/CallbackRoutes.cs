using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits one operation's callbacks as the routes the server delivers to. A callback is not
/// something the client calls, so the operation takes no method for it: this class holds a
/// <c>const string</c> per declared callback — the runtime expression the document writes, which is
/// the route the server sends to — and documents it with the payload type the server sends, so a
/// caller that hosts a receiver knows both the route and the shape it receives.
/// </summary>
/// <remarks>
/// The payload is a model like any other: the loader registers the callback's request body as
/// <c>&lt;callback&gt;Payload</c> before the plan is built, so this emitter only names the route.
/// </remarks>
internal static class CallbackRoutes
{
    /// <summary>The suffix the class takes after the method name whose callbacks it names.</summary>
    internal const string Suffix = "Callbacks";

    /// <summary>True when the operation declares a callback, so it has routes to name.</summary>
    internal static bool Applies(OperationInfo operation) => operation.Callbacks.Count > 0;

    /// <summary>
    /// Renders one class per operation that declares a callback, and answers the files beside the
    /// names of the classes they declare. A callback's request body is the request half of that
    /// operation, so the class lands beside the request models whatever the model-domain policy
    /// chose for the schemas.
    /// </summary>
    internal static (IReadOnlyList<GeneratedSource> Sources, IReadOnlyList<string> Names) Emit(
        CallbackRoutesRequest request)
    {
        var rendered = request.Source.Operations
            .Where(Applies)
            .Select(operation =>
            {
                var name = GeneratedTypeName.Take(
                    GeneratedTypeName.Stem(request.Names[operation]),
                    Suffix,
                    request.Source);

                return (
                    Name: name,
                    Source: GeneratedFile.Render(
                        WriteClass(name, operation, request.Source),
                        Path.Combine(
                            request.Directory,
                            ModelDirection.Requests,
                            request.Settings.FileName(name)),
                        request.Settings.ContractsNamespace));
            })
            .ToList();

        return (
            rendered.Select(static item => item.Source).ToList(),
            rendered.Select(static item => item.Name).ToList());
    }

    /// <summary>The class and one route constant per callback, in document order.</summary>
    private static CodeWriter WriteClass(string name, OperationInfo operation, DocumentPlan source)
    {
        var call = Naming.Xml(operation.Verb.ToUpperInvariant() + " " + operation.Path);
        var writer = CodeWriter.Empty
            .WithLine($"/// <summary>The callbacks of <c>{call}</c>: the routes the server delivers to.</summary>")
            .WithLine($"public static class {name}")
            .WithLine("{")
            .WithIndent();

        var taken = new HashSet<string>(StringComparer.Ordinal) { name };
        for (var index = 0; index < operation.Callbacks.Count; index++)
        {
            var callback = operation.Callbacks[index];
            var member = Unique(taken, Naming.Pascal(callback.Name));
            if (index > 0)
            {
                writer = writer.WithLine();
            }

            writer = writer
                .WithLine($"/// <summary>{Describe(callback, source)}</summary>")
                .WithLine($"public const string {member} = \"{Naming.Literal(callback.Expression)}\";");
        }

        return writer
            .WithOutdent()
            .WithLine("}");
    }

    /// <summary>
    /// What one route is: the expression the server delivers to, and the model its payload is read
    /// as. A callback whose body names no model of its own — a component reference, an array, a
    /// media type the generator does not type — says what it does send without naming a type it
    /// would have to guess.
    /// </summary>
    private static string Describe(CallbackInfo callback, DocumentPlan source) =>
        PayloadName(callback, source) is { } payload
            ? $"The <c>{Naming.Xml(callback.Expression)}</c> route, which the server delivers to with " +
                $"<see cref=\"{payload}\"/> as the payload."
            : $"The <c>{Naming.Xml(callback.Expression)}</c> route, which the server delivers to with " +
                $"the <c>{Naming.Xml(callback.Name)}</c> callback's request body as the payload.";

    /// <summary>
    /// The model a callback's payload is read as: the class the loader registered for the inline
    /// body, or the component type a body written as a <c>$ref</c> names.
    /// </summary>
    private static string? PayloadName(CallbackInfo callback, DocumentPlan source)
    {
        if (callback.Operation.Body is not { } body)
        {
            return null;
        }

        // A sequence is delivered as its entries, so the link names the list of them.
        if (body.IsSequence)
        {
            return body.Model is { } entry ? $"IReadOnlyList<{entry}>" : null;
        }

        if (body.Schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (SchemaTypes.Reference(body.Schema) is { } reference)
        {
            return source.TypeNameOf(reference);
        }

        return body.Model;
    }

    /// <summary>
    /// The constant a callback takes: its name read as an identifier, kept unique against the class
    /// name and the names already taken, so two callbacks whose keys read the same keep a member
    /// each.
    /// </summary>
    private static string Unique(HashSet<string> taken, string candidate)
    {
        while (!taken.Add(candidate))
        {
            candidate += "_";
        }

        return candidate;
    }
}