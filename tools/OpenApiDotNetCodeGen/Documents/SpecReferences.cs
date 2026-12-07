using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Imports what a document reaches through a <c>$ref</c> that names another file or a URL, so a
/// document split across files reads like the one file a bundle would be. The target is copied into
/// the component table its position needs — a schema beside the components, a parameter beside the
/// parameters — and the reference becomes local, which is the only form the rest of the generator
/// reads.
/// </summary>
internal static class SpecReferences
{
    /// <summary>
    /// Rewrites every external reference <paramref name="document"/> reaches, reading each file
    /// relative to the document that writes the reference and each URL with one GET. A URL is read
    /// into a component the same way a file is, so a remote base or subtype is typed rather than
    /// reported; a scheme this run does not fetch stays external and lint keeps warning about it.
    /// <paramref name="fetch"/> answers a URL, and a run that has none — the compiler-facing build,
    /// which reaches no network — leaves every URL external.
    /// </summary>
    public static Result<JsonObject, DocumentFailure> Resolve(
        JsonObject document,
        string path,
        Func<string, Result<JsonObject, DocumentFailure>>? fetch = null) =>
        new Resolution(document, path, fetch).Run();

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
        private readonly Func<string, Result<JsonObject, DocumentFailure>>? _fetch;
        private readonly Dictionary<string, JsonObject> _documents = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _imported = new(StringComparer.Ordinal);

        public Resolution(
            JsonObject document,
            string path,
            Func<string, Result<JsonObject, DocumentFailure>>? fetch)
        {
            _document = document;
            _path = Path.GetFullPath(path);
            _fetch = fetch;
            _documents[_path] = document;
        }

        public Result<JsonObject, DocumentFailure> Run() =>
            Walk(_document, Table.None, _path).Map(_ => _document);

        /// <summary>
        /// Rewrites every reference below <paramref name="node"/>, stopping at the first one that
        /// cannot be read: the run has no document to generate from, so nothing below it matters.
        /// </summary>
        private Result<Unit, DocumentFailure> Walk(JsonNode? node, Table table, string source)
        {
            switch (node)
            {
                case JsonObject item:
                    foreach (var (key, value) in item.ToList())
                    {
                        if (key == "$ref" && Text(value) is { } reference)
                        {
                            var local = Rewrite(reference, source, table);
                            if (local.Failed)
                            {
                                return local.Map(static _ => Unit.Value);
                            }

                            if (local.Value != reference)
                            {
                                item[key] = JsonValue.Create(local.Value);
                            }

                            continue;
                        }

                        // A discriminator mapping value is a reference written as a string, and a
                        // base or a target in another file names a model there.
                        if (key == "discriminator" &&
                            value is JsonObject discriminator &&
                            discriminator["mapping"] is JsonObject mapping)
                        {
                            var mapped = Map(mapping, source);
                            if (mapped.Failed)
                            {
                                return mapped;
                            }
                        }

                        if (PayloadKeys.Contains(key) || IsExtension(key) || key is "callbacks" or "webhooks")
                        {
                            continue;
                        }

                        var descended = Walk(value, TableFor(key, table), source);
                        if (descended.Failed)
                        {
                            return descended;
                        }
                    }

                    break;
                case JsonArray array:
                    for (var index = 0; index < array.Count; index++)
                    {
                        var descended = Walk(array[index], table, source);
                        if (descended.Failed)
                        {
                            return descended;
                        }
                    }

                    break;
            }

            return Result<Unit, DocumentFailure>.Ok(Unit.Value);
        }

        private Result<Unit, DocumentFailure> Map(JsonObject mapping, string source)
        {
            foreach (var (value, target) in mapping.ToList())
            {
                if (Text(target) is not { } reference)
                {
                    continue;
                }

                var local = Rewrite(reference, source, Table.Schemas);
                if (local.Failed)
                {
                    return local.Map(static _ => Unit.Value);
                }

                if (local.Value != reference)
                {
                    mapping[value] = JsonValue.Create(local.Value);
                }
            }

            return Result<Unit, DocumentFailure>.Ok(Unit.Value);
        }

        /// <summary>
        /// The local reference that stands for <paramref name="reference"/> read in
        /// <paramref name="source"/>, or the reference itself when it stays external: a scheme this
        /// run does not read, and a target no component table can hold, are left to lint. A reference
        /// that names nothing is the failure the run reports.
        /// </summary>
        private Result<string, DocumentFailure> Rewrite(string reference, string source, Table table)
        {
            var hash = reference.IndexOf('#');
            var file = hash < 0 ? reference : reference[..hash];
            var fragment = hash < 0 ? string.Empty : reference[(hash + 1)..];

            if (file.Length == 0)
            {
                // The document's own pointers are local already; those of an imported file name its
                // components and have to be imported beside it.
                return source == _path
                    ? Result<string, DocumentFailure>.Ok(reference)
                    : Import(source, fragment, table).Map(local => local ?? reference);
            }

            // A URI a schema in the referring document declares as its $id names that schema, not a
            // document beside it, so the reference stays for the loader to resolve.
            if (_documents.TryGetValue(source, out var document) &&
                JsonPointers.Resolve(document, file) is not null)
            {
                return Result<string, DocumentFailure>.Ok(reference);
            }

            if (IsRemote(file))
            {
                return IsFetchable(file) && _fetch is not null
                    ? Import(file, fragment, table).Map(local => local ?? reference)
                    : Result<string, DocumentFailure>.Ok(reference);
            }

            string target;
            try
            {
                // A reference written inside a fetched document is relative to that URL, so it is
                // resolved the way a browser would rather than against a folder on this machine.
                target = IsRemote(source)
                    ? new Uri(new Uri(source, UriKind.Absolute), file).AbsoluteUri
                    : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, file));
            }
            catch (Exception exception) when (exception is
                ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
            {
                return Result<string, DocumentFailure>.Ok(reference);
            }

            return Import(target, fragment, table).Map(local => local ?? reference);
        }

        /// <summary>
        /// The local reference that replaces <paramref name="source"/>'s <paramref name="fragment"/>,
        /// or a succeeded result holding <see langword="null"/> when the target is not something a
        /// component table holds, which leaves the reference as written for lint to report. The
        /// memo is written before the content is walked, so a document that references itself,
        /// directly or through another one, imports once.
        /// </summary>
        private Result<string?, DocumentFailure> Import(string source, string fragment, Table table)
        {
            var key = source + "#" + fragment;
            if (_imported.TryGetValue(key, out var known))
            {
                return Result<string?, DocumentFailure>.Ok(known);
            }

            var read = DocumentOf(source, key);
            if (read.Failed)
            {
                return read.Map<string?>(static _ => null);
            }

            var document = read.Value;
            var target = fragment.Length == 0 ? document : JsonPointers.Resolve(document, "#" + fragment);
            if (target is null)
            {
                return Result<string?, DocumentFailure>.Fail(
                    new DocumentFailure.UnresolvedReference(key));
            }

            if (source == _path && ComponentPath(fragment) is not null)
            {
                return Result<string?, DocumentFailure>.Ok("#" + fragment);
            }

            if (target is not JsonObject && !IsBoolean(target))
            {
                return Result<string?, DocumentFailure>.Ok(null);
            }

            var named = ComponentPath(fragment);
            var chosen = named?.Table ?? (table == Table.None ? Table.Schemas : table);
            var name = named?.Name ?? LastSegment(fragment) ?? Path.GetFileNameWithoutExtension(source);
            var placement = TableOf(TableKey(chosen));
            if (placement is null)
            {
                return Result<string?, DocumentFailure>.Ok(null);
            }

            var imported = Unique(placement, Sanitize(name));
            var local = $"#/components/{TableKey(chosen)}/{imported}";
            _imported[key] = local;

            var copy = target.DeepClone();
            placement[imported] = copy;
            var walked = Walk(copy, chosen, source);
            return walked.Failed
                ? walked.Map<string?>(static _ => null)
                : Result<string?, DocumentFailure>.Ok(local);
        }

        /// <summary>
        /// The document <paramref name="source"/> names — a file read from disk or a URL read with
        /// one GET — kept so the second reference into it costs nothing. A failure from the fetcher
        /// is already written against the URL, so it is returned as it stands.
        /// </summary>
        private Result<JsonObject, DocumentFailure> DocumentOf(string source, string reference)
        {
            if (_documents.TryGetValue(source, out var document))
            {
                return Result<JsonObject, DocumentFailure>.Ok(document);
            }

            if (IsRemote(source))
            {
                if (_fetch is null)
                {
                    return Result<JsonObject, DocumentFailure>.Fail(
                        new DocumentFailure.UnreadableDocument(source, "this run reads no URL"));
                }

                var fetched = _fetch(source);
                if (fetched.Failed)
                {
                    return fetched;
                }

                _documents[source] = fetched.Value;
                return fetched;
            }

            if (!File.Exists(source))
            {
                return Result<JsonObject, DocumentFailure>.Fail(
                    new DocumentFailure.MissingDocument(reference, source));
            }

            Result<JsonObject, DocumentFailure> read;
            try
            {
                read = SpecDocument.Load(source);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return Result<JsonObject, DocumentFailure>.Fail(
                    new DocumentFailure.UnreadableDocument(source, exception.Message));
            }

            if (read.Failed)
            {
                return Result<JsonObject, DocumentFailure>.Fail(
                    new DocumentFailure.UnreadableDocument(source, read.Failure!.Message));
            }

            document = read.Value;
            _documents[source] = document;
            return Result<JsonObject, DocumentFailure>.Ok(document);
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

        /// <summary>The one scheme this run reads, since a <c>urn</c> or a bare authority has no body.</summary>
        private static bool IsFetchable(string file) =>
            file.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            file.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        private static string? Text(JsonNode? node) =>
            node is JsonValue value && value.TryGetValue<string>(out var found) ? found : null;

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
                    Framework.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'
                        ? character
                        : '-');
            }

            return builder.Length == 0 ? "Imported" : builder.ToString();
        }
    }
}