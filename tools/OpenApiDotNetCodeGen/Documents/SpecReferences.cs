using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Imports what a document reaches through a <c>$ref</c> that names another file, so a document split
/// across files reads like the one file a bundle would be. The target is copied into the component
/// table its position needs — a schema beside the components, a parameter beside the parameters — and
/// the reference becomes local, which is the only form the rest of the generator reads.
/// </summary>
internal static class SpecReferences
{
    /// <summary>
    /// Rewrites every external reference <paramref name="document"/> reaches, reading each file
    /// relative to the document that writes the reference. A remote URL is not fetched: fetching would
    /// make a run depend on the network, so it stays external and lint keeps warning about it.
    /// </summary>
    public static void Resolve(JsonObject document, string path) =>
        new Resolution(document, path).Run();

    /// <summary>The component tables an imported target can be placed in.</summary>
    private enum Table
    {
        None,
        Schemas,
        Parameters,
        RequestBodies,
        Responses,
        Headers,
        PathItems,
    }

    /// <summary>Keys whose values are literal payloads, so a <c>$ref</c> inside them is data.</summary>
    private static readonly HashSet<string> PayloadKeys =
        new(StringComparer.Ordinal) { "example", "examples", "default", "enum", "const" };

    private sealed class Resolution
    {
        private readonly JsonObject _document;
        private readonly string _path;
        private readonly Dictionary<string, JsonObject> _documents = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _imported = new(StringComparer.Ordinal);

        public Resolution(JsonObject document, string path)
        {
            _document = document;
            _path = Path.GetFullPath(path);
            _documents[_path] = document;
        }

        public void Run() => Walk(_document, Table.None, _path);

        private void Walk(JsonNode? node, Table table, string source)
        {
            switch (node)
            {
                case JsonObject item:
                    foreach (var (key, value) in item.ToList())
                    {
                        if (key == "$ref" && TryText(value, out var reference))
                        {
                            var local = Rewrite(reference, source, table);
                            if (local != reference)
                            {
                                item[key] = JsonValue.Create(local);
                            }

                            continue;
                        }

                        // A discriminator mapping value is a reference written as a string, and a
                        // base or a target in another file names a model there.
                        if (key == "discriminator" &&
                            value is JsonObject discriminator &&
                            discriminator["mapping"] is JsonObject mapping)
                        {
                            Map(mapping, source);
                        }

                        if (PayloadKeys.Contains(key) || IsExtension(key) || key is "callbacks" or "webhooks")
                        {
                            continue;
                        }

                        Walk(value, TableFor(key, table), source);
                    }

                    break;
                case JsonArray array:
                    for (var index = 0; index < array.Count; index++)
                    {
                        Walk(array[index], table, source);
                    }

                    break;
            }
        }

        private void Map(JsonObject mapping, string source)
        {
            foreach (var (value, target) in mapping.ToList())
            {
                if (TryText(target, out var reference))
                {
                    var local = Rewrite(reference, source, Table.Schemas);
                    if (local != reference)
                    {
                        mapping[value] = JsonValue.Create(local);
                    }
                }
            }
        }

        /// <summary>
        /// The local reference that stands for <paramref name="reference"/> read in
        /// <paramref name="source"/>, or the reference itself when it stays external: a URL is not
        /// fetched, and a target no component table can hold is left to lint.
        /// </summary>
        private string Rewrite(string reference, string source, Table table)
        {
            var hash = reference.IndexOf('#');
            var file = hash < 0 ? reference : reference[..hash];
            var fragment = hash < 0 ? string.Empty : reference[(hash + 1)..];

            if (file.Length == 0)
            {
                // The document's own pointers are local already; those of an imported file name its
                // components and have to be imported beside it.
                return source == _path ? reference : Import(source, fragment, table) ?? reference;
            }

            if (IsRemote(file))
            {
                return reference;
            }

            string target;
            try
            {
                target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, file));
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return reference;
            }

            return Import(target, fragment, table) ?? reference;
        }

        /// <summary>
        /// The local reference that replaces <paramref name="source"/>'s <paramref name="fragment"/>,
        /// or <see langword="null"/> when the target is not something a component table holds. The
        /// memo is written before the content is walked, so a file that references itself, directly or
        /// through another file, imports once.
        /// </summary>
        private string? Import(string source, string fragment, Table table)
        {
            var key = source + "#" + fragment;
            if (_imported.TryGetValue(key, out var known))
            {
                return known;
            }

            var document = DocumentOf(source, key);
            var target = fragment.Length == 0 ? document : JsonPointers.Resolve(document, "#" + fragment);
            if (target is null)
            {
                throw new InvalidOperationException(
                    $"the reference '{key}' does not resolve.");
            }

            if (source == _path && ComponentPath(fragment) is not null)
            {
                return "#" + fragment;
            }

            if (target is not JsonObject && !IsBoolean(target))
            {
                return null;
            }

            var named = ComponentPath(fragment);
            var chosen = named?.Table ?? (table == Table.None ? Table.Schemas : table);
            var name = named?.Name ?? LastSegment(fragment) ?? Path.GetFileNameWithoutExtension(source);
            var placement = TableOf(TableKey(chosen));
            if (placement is null)
            {
                return null;
            }

            var imported = Unique(placement, Sanitize(name));
            var local = $"#/components/{TableKey(chosen)}/{imported}";
            _imported[key] = local;

            var copy = target.DeepClone();
            placement[imported] = copy;
            Walk(copy, chosen, source);
            return local;
        }

        private JsonObject DocumentOf(string source, string reference)
        {
            if (_documents.TryGetValue(source, out var document))
            {
                return document;
            }

            if (!File.Exists(source))
            {
                throw new InvalidOperationException(
                    $"the reference '{reference}' names '{source}', which does not exist.");
            }

            try
            {
                document = SpecDocument.Load(source);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                throw new InvalidOperationException(
                    $"the document '{source}' could not be read: {exception.Message}",
                    exception);
            }

            _documents[source] = document;
            return document;
        }

        /// <summary>
        /// The component table and member a fragment names, or <see langword="null"/> when it names a
        /// position rather than a component — a <c>$defs</c> member or a path item, say — which is
        /// placed by the table of the position that references it.
        /// </summary>
        private static (Table Table, string Name)? ComponentPath(string fragment)
        {
            const string prefix = "/components/";
            if (!fragment.StartsWith(prefix, StringComparison.Ordinal))
            {
                return null;
            }

            var rest = fragment[prefix.Length..];
            var slash = rest.IndexOf('/');
            if (slash <= 0 || rest.IndexOf('/', slash + 1) >= 0)
            {
                return null;
            }

            var table = rest[..slash] switch
            {
                "schemas" => Table.Schemas,
                "parameters" => Table.Parameters,
                "requestBodies" => Table.RequestBodies,
                "responses" => Table.Responses,
                "headers" => Table.Headers,
                "pathItems" => Table.PathItems,
                _ => Table.None,
            };

            return table == Table.None ? null : (table, Unescape(rest[(slash + 1)..]));
        }

        private JsonObject? TableOf(string key)
        {
            if (_document["components"] is null)
            {
                _document["components"] = new JsonObject();
            }

            if (_document["components"] is not JsonObject components)
            {
                return null;
            }

            if (components[key] is null)
            {
                components[key] = new JsonObject();
            }

            return components[key] as JsonObject;
        }

        /// <summary>
        /// A name a class can be generated from and a pointer can reach, made distinct from every name
        /// the table already holds — compared as the Pascal-cased type name, since <c>pet</c> and
        /// <c>Pet</c> are one class.
        /// </summary>
        private static string Unique(JsonObject table, string name)
        {
            var used = new HashSet<string>(
                table.Select(static entry => Naming.Pascal(entry.Key)),
                StringComparer.Ordinal);
            used.Remove(string.Empty);

            var candidate = name;
            for (var suffix = 2; !used.Add(Naming.Pascal(candidate)); suffix++)
            {
                candidate = name + suffix.ToString(CultureInfo.InvariantCulture);
            }

            return candidate;
        }

        private static string TableKey(Table table) => table switch
        {
            Table.Schemas => "schemas",
            Table.Parameters => "parameters",
            Table.RequestBodies => "requestBodies",
            Table.Responses => "responses",
            Table.Headers => "headers",
            Table.PathItems => "pathItems",
            _ => "schemas",
        };

        /// <summary>
        /// The table a key's value belongs to. A schema keyword names a schema; the rest are the
        /// containers the loader reads beside a path, and anything else inherits the table of the
        /// position it is written in.
        /// </summary>
        private static Table TableFor(string key, Table parent) => key switch
        {
            "schemas" or "properties" or "patternProperties" or "$defs" or "definitions" or
            "dependentSchemas" or "schema" or "items" or "prefixItems" or "additionalProperties" or
            "additionalItems" or "not" or "allOf" or "anyOf" or "oneOf" or "if" or "then" or "else" or
            "contains" or "propertyNames" or "unevaluatedProperties" or "unevaluatedItems" =>
                Table.Schemas,
            "parameters" => Table.Parameters,
            "requestBody" or "requestBodies" => Table.RequestBodies,
            "responses" => Table.Responses,
            "headers" => Table.Headers,
            "paths" or "pathItems" => Table.PathItems,
            _ => parent,
        };

        private static bool IsBoolean(JsonNode node) =>
            node is JsonValue value &&
            value.GetValueKind() is JsonValueKind.True or JsonValueKind.False;

        private static bool IsExtension(string key) =>
            key.StartsWith("x-", StringComparison.Ordinal);

        private static bool IsRemote(string file) =>
            file.Contains("://", StringComparison.Ordinal) ||
            file.StartsWith("//", StringComparison.Ordinal) ||
            file.StartsWith("urn:", StringComparison.OrdinalIgnoreCase);

        private static bool TryText(JsonNode? node, out string text)
        {
            if (node is JsonValue value && value.TryGetValue<string>(out var found))
            {
                text = found;
                return true;
            }

            text = string.Empty;
            return false;
        }

        private static string? LastSegment(string fragment)
        {
            var slash = fragment.LastIndexOf('/');
            var segment = slash < 0 ? fragment : fragment[(slash + 1)..];
            return segment.Length == 0 ? null : Unescape(segment);
        }

        private static string Unescape(string segment) =>
            segment.Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);

        private static string Sanitize(string name)
        {
            var builder = new StringBuilder(name.Length);
            foreach (var character in name)
            {
                builder.Append(
                    char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'
                        ? character
                        : '-');
            }

            return builder.Length == 0 ? "Imported" : builder.ToString();
        }
    }
}