using System.Text;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>The names one run writes and the namespace they live in.</summary>
internal readonly record struct SpecNames(
    string Namespace,
    string ContractsNamespace,
    string ClientClassName,
    string ApiInterfaceName,
    string DiscriminatorAttributeName,
    string ServiceName);

/// <summary>
/// Derives the product names from the document, so the generator names the API it is pointed at
/// rather than one built into it. An explicit option always wins; otherwise <c>info.title</c> is
/// used with a version tail and boilerplate words such as <c>API</c> or <c>REST</c> dropped, and the
/// spec file name is the last resort.
/// </summary>
internal static class SpecIdentity
{
    private static readonly char[] Separators =
        [' ', '\t', '-', '_', '.', '/', ':', ',', ';', '(', ')', '[', ']', '&', '+'];

    private static readonly HashSet<string> Boilerplate = new(StringComparer.OrdinalIgnoreCase)
    {
        "api", "apis", "rest", "openapi", "spec", "specification", "document", "service",
    };

    public static SpecNames Resolve(GenerationOptions options, JsonObject document)
    {
        var service = options.ServiceName ?? ServiceName(document, options.SpecPath);
        var name = options.Namespace ?? service;
        return new SpecNames(
            name,
            options.ContractsNamespace ?? name + ".Contracts",
            options.ClientClassName ?? service + "Client",
            options.ApiInterfaceName ?? "I" + service + "Api",
            options.DiscriminatorAttributeName ?? service + "Discriminator",
            service);
    }

    /// <summary>
    /// One PascalCase word for the product: <c>info.title</c> first, then the spec file stem, then
    /// <c>Api</c>. Any of the five names can still be overridden.
    /// </summary>
    public static string ServiceName(JsonObject document, string specPath)
    {
        var title = document["info"] is JsonObject info ? Text(info["title"]) : null;
        return Words(title) ?? Words(Path.GetFileNameWithoutExtension(specPath)) ?? "Api";
    }

    /// <summary>
    /// The reserved <c>example.com</c> base URL a document without a server falls back to, named after
    /// the service so the placeholder is recognisable: <c>Stripe</c> gives
    /// <c>https://stripe.example.com/api/</c>. RFC 2606 reserves the domain, so it never resolves.
    /// </summary>
    public static string PlaceholderBaseUrl(string serviceName)
    {
        var label = new StringBuilder();
        foreach (var character in serviceName)
        {
            var lower = char.ToLowerInvariant(character);
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                label.Append(lower);
            }
            else if (label.Length > 0 && label[^1] != '-')
            {
                label.Append('-');
            }
        }

        var host = label.ToString().Trim('-');
        if (host.Length > 63)
        {
            host = host[..63].TrimEnd('-');
        }

        return $"https://{(host.Length == 0 ? "api" : host)}.example.com/api/";
    }

    private static string? Words(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var word in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            // "Acme 2026.3" and "Stripe_2026-11-18" name a version after the product, and so does
            // the lettered form "GitHub v3" the endpoint naming already treats as a version.
            if (word.All(char.IsDigit) || EndpointNaming.IsVersionSegment(word))
            {
                break;
            }

            if (Boilerplate.Contains(word))
            {
                continue;
            }

            builder.Append(Naming.Pascal(word));
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
