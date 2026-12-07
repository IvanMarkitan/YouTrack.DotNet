using System.Globalization;
using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits one operation's callbacks as the routes the server delivers to, and one receiver per
/// callback for the host that answers them. A callback is not something the client calls, so the
/// operation takes no method for it: this class holds a <c>const string</c> per declared callback —
/// the runtime expression the document writes, which is the route the server sends to — and the
/// receiver interface a host implements to read what that route delivers.
/// </summary>
/// <remarks>
/// The payload is a model like any other: the loader registers the callback's request body as
/// <c>&lt;callback&gt;Payload</c> before the plan is built, so this emitter only names the route and
/// the interface.
/// </remarks>
internal static class CallbackRoutes
{
    /// <summary>The suffix the class takes after the method name whose callbacks it names.</summary>
    internal const string Suffix = "Callbacks";

    /// <summary>True when the operation declares a callback, so it has routes to name.</summary>
    internal static bool Applies(OperationInfo operation) => operation.Callbacks.Count > 0;

    /// <summary>
    /// Renders one class per operation that declares a callback and one receiver per callback, and
    /// answers the files beside the class names and the deliveries they declare, so the scaffold
    /// that registers them knows which interface serves which route. A callback's request body is
    /// the request half of that operation, so both land beside the request models whatever the
    /// model-domain policy chose for the schemas.
    /// </summary>
    internal static (
        IReadOnlyList<GeneratedSource> Sources,
        IReadOnlyList<string> Names,
        IReadOnlyList<Delivery> Deliveries) Emit(CallbackRoutesRequest request)
    {
        var classes = request.Source.Operations
            .Where(Applies)
            .Select(operation => (
                Operation: operation,
                Name: GeneratedTypeName.Take(
                    GeneratedTypeName.Stem(request.Names[operation]),
                    Suffix,
                    request.Source)))
            .ToList();

        // One route is answered once, however many operations declare it, so two callbacks that
        // deliver to the same place share the receiver the payload is typed by.
        var candidates = classes
            .SelectMany(static entry => entry.Operation.Callbacks)
            .GroupBy(
                static callback => callback.Operation.Verb.ToUpperInvariant() + " " + callback.Expression,
                StringComparer.Ordinal)
            .Select(static group => group.First())

            // A callback that delivers a body the generator does not read as JSON has no payload to
            // hand a receiver, so it names its route and no interface.
            .Select(callback => (
                Callback: callback,
                Payload: DeliveryPayload.Read(callback.Operation, request.Source)))
            .Where(static item => item.Payload is not null)
            .ToList();

        var taken = new HashSet<string>(
            request.Source.Schemas.Select(static schema => schema.TypeName),
            StringComparer.Ordinal);

        var rendered = candidates
            .Select(item =>
            {
                var name = UniqueStem(taken, "I" + Naming.Pascal(item.Callback.Name) + Delivery.Suffix);
                return (
                    Name: name,
                    item.Payload,
                    Delivery: new Delivery
                    {
                        Interface = name,
                        Payload = item.Payload!.Value.Type,
                        ContentTypes = DeliveryPayload.ContentTypes(item.Callback.Operation),
                        Verb = item.Callback.Operation.Verb.ToUpperInvariant(),
                        Route = item.Callback.Expression,
                    });
            })
            .ToList();

        var sources = classes
            .Select(entry => GeneratedFile.Render(
                WriteClass(entry.Name, entry.Operation, request.Source),
                Path.Combine(request.Directory, ModelDirection.Requests, request.Settings.FileName(entry.Name)),
                request.Settings.ContractsNamespace))
            .Concat(rendered.Select(item => GeneratedFile.Render(
                WriteReceiver(item.Name, item.Delivery, item.Payload!.Value.Named),
                Path.Combine(request.Directory, ModelDirection.Requests, request.Settings.FileName(item.Name)),
                request.Settings.ContractsNamespace)))
            .ToList();

        return (
            sources,
            classes.Select(static entry => entry.Name).ToList(),
            rendered.Select(static item => item.Delivery).ToList());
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
    /// The interface and the one method a host implements to read what the callback delivers, so
    /// the dispatcher can hand a delivery to it by the route and verb the server used.
    /// </summary>
    private static CodeWriter WriteReceiver(string typeName, Delivery delivery, bool named)
    {
        var call = Naming.Xml(delivery.Verb + " " + delivery.Route);
        var reads = named
            ? $"Reads the <see cref=\"{Naming.Cref(delivery.Payload)}\"/> the server delivers."
            : "Reads the delivery as raw JSON, because the document does not type the body.";

        return CodeWriter.Empty
            .WithLine(
                $"/// <summary>The receiver of the <c>{call}</c> callback: the payload the server " +
                "delivers to the route the operation names.</summary>")
            .WithLine($"public interface {typeName}")
            .WithLine("{")
            .WithIndent()
            .WithLine($"/// <summary>{reads}</summary>")
            .WithLine($"void Receive({delivery.Payload} payload);")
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

    /// <summary>
    /// The interface a callback takes, kept unique against the models and the receivers already
    /// named, so two callback keys that read alike keep an interface each.
    /// </summary>
    private static string UniqueStem(HashSet<string> taken, string stem)
    {
        var candidate = stem;
        for (var number = 2; !taken.Add(candidate); number++)
        {
            candidate = stem + number.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }
}