using System.Globalization;
using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits one receiver per webhook: the payload the server sends and the method a host implements to
/// read it. A webhook is the one operation a client never makes — the server sends it to a URL the
/// caller registers with the provider — so the document names no route and no client method, only
/// the shape of the delivery, and a <c>public interface I&lt;Webhook&gt;Receiver</c> is how that
/// shape reaches a caller.
/// </summary>
/// <remarks>
/// The payload is a model like any other: the loader registers the webhook's request body as
/// <c>&lt;webhook&gt;Payload</c> before the plan is built, so this emitter only names the interface.
/// </remarks>
internal static class WebhookReceivers
{
    /// <summary>The suffix the interface takes after the webhook's name.</summary>
    internal const string Suffix = "Receiver";

    /// <summary>
    /// Renders one interface per webhook name, and answers the files beside the receivers they
    /// declare, so the scaffold that registers them knows which interface serves which webhook. A
    /// webhook's body is the payload a receiver reads, so the interface lands beside the request
    /// models whatever the model-domain policy chose for the schemas.
    /// </summary>
    internal static (IReadOnlyList<GeneratedSource> Sources, IReadOnlyList<WebhookReceiver> Receivers) Emit(
        WebhookReceiversRequest request)
    {
        var taken = new HashSet<string>(
            request.Source.Schemas.Select(static schema => schema.TypeName),
            StringComparer.Ordinal);

        var rendered = request.Source.Webhooks
            .Select(webhook => (Webhook: webhook, Payload: Payload(webhook.Operation, request.Source)))
            .Where(static item => item.Payload is not null)

            // One webhook is named once, however many verbs it declares, so two deliveries of one
            // name share the receiver the payload is typed by.
            .GroupBy(static item => item.Webhook.Name, StringComparer.Ordinal)
            .Select(static group => group.First())
            .Select(delivery =>
            {
                var typeName = Unique(taken, "I" + Naming.Pascal(delivery.Webhook.Name) + Suffix);
                return (
                    Receiver: new WebhookReceiver(
                        delivery.Webhook.Name,
                        typeName,
                        delivery.Payload!.Value.Type,
                        ContentTypes(delivery.Webhook.Operation)),
                    Source: GeneratedFile.Render(
                        Write(typeName, delivery.Webhook, delivery.Payload!.Value),
                        Path.Combine(
                            request.Directory,
                            ModelDirection.Requests,
                            request.Settings.FileName(typeName)),
                        request.Settings.ContractsNamespace));
            })
            .ToList();

        return (
            rendered.Select(static item => item.Source).ToList(),
            rendered.Select(static item => item.Receiver).ToList());
    }

    /// <summary>The interface and the one method a host implements to read the delivery.</summary>
    private static CodeWriter Write(
        string typeName,
        WebhookInfo webhook,
        (string Type, bool Named) payload)
    {
        var name = Naming.Xml(webhook.Name);
        var reads = payload.Named
            ? $"Reads the <see cref=\"{Naming.Cref(payload.Type)}\"/> the server sends."
            : "Reads the delivery as raw JSON, because the document does not type the body.";

        return CodeWriter.Empty
            .WithLine(
                $"/// <summary>The receiver of the <c>{name}</c> webhook: the payload the server sends " +
                "to the URL you register with the provider.</summary>")
            .WithLine($"public interface {typeName}")
            .WithLine("{")
            .WithIndent()
            .WithLine($"/// <summary>{reads}</summary>")
            .WithLine($"void Receive({payload.Type} payload);")
            .WithOutdent()
            .WithLine("}");
    }

    /// <summary>
    /// The type a webhook's payload is read as: the class the loader registered for an inline body,
    /// the component's own type for a body written as a <c>$ref</c>, the base a union shares, and raw
    /// JSON when the document types none. A webhook whose operation has no JSON body carries nothing
    /// to receive, so it yields no receiver.
    /// </summary>
    private static (string Type, bool Named)? Payload(OperationInfo operation, DocumentPlan source)
    {
        if (operation.Body is not { Kind: BodyKind.Json } body)
        {
            return null;
        }

        // A sequence is delivered as its entries, so the receiver reads the list of them.
        if (body.IsSequence)
        {
            return body.Model is { } entry
                ? ($"IReadOnlyList<{entry}>", true)
                : ("JsonElement", false);
        }

        if (body.Schema.ValueKind != JsonValueKind.Object)
        {
            return ("JsonElement", false);
        }

        // A body written as a JSON array is delivered as its entries, the way a client sends one, so
        // the receiver reads the list rather than one entry of the delivery.
        if (SchemaTypes.Name(body.Schema) == "array" && body.Schema.TryGetProperty("items", out var items))
        {
            var element = SchemaTypes.Reference(items) is { } item && source.TypeNameOf(item) is { } namedEntry
                ? namedEntry
                : body.Model;
            return element is { } entry
                ? ($"IReadOnlyList<{entry}>", true)
                : ("JsonElement", false);
        }

        if (SchemaTypes.Reference(body.Schema) is { } reference && source.TypeNameOf(reference) is { } named)
        {
            return (named, true);
        }

        return body.Model is { } model
            ? (model, true)
            : source.UnionTypeName(body.Schema) is { } union
                ? (union, true)
                : ("JsonElement", false);
    }

    /// <summary>
    /// The media types a webhook declares for its body, narrowed to the ones read as JSON: the
    /// receiver deserializes the delivery, so a representation the document writes another way is
    /// not one it could read. A body whose content map was not read keeps the media type the
    /// generator selected, so a tree written before this list existed still dispatches.
    /// </summary>
    private static IReadOnlyList<string> ContentTypes(OperationInfo operation) =>
        operation.Body is { } body
            ? body.ContentTypes
                .Where(MediaTypes.IsJson)
                .DefaultIfEmpty(body.ContentType)
                .ToList()
            : [];

    /// <summary>
    /// The interface a webhook takes: its name read as an identifier behind the <c>I</c> convention,
    /// kept unique against the models and the receivers already named, so two names that read alike
    /// keep an interface each.
    /// </summary>
    private static string Unique(HashSet<string> taken, string stem)
    {
        var candidate = stem;
        for (var number = 2; !taken.Add(candidate); number++)
        {
            candidate = stem + number.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }
}