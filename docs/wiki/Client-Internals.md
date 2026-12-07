# Client internals

[Project layout](Project-Layout) says which files are hand-written. This page explains what the
hand-written half actually does with a call, so you can predict its behaviour when a response looks
wrong or when you need to change it.

Everything below lives in `src/YouTrack.DotNet/` and survives regeneration. The generated half only
adds one method per operation and builds URLs from `ApiEndpoints`; it never bypasses these helpers.

## The path of one call

A generated method is a thin adapter:

```csharp
var queryParameters = new List<KeyValuePair<string, string?>>();
if (parameters.Query is not null) queryParameters.Add(new("query", parameters.Query));
if (parameters.Fields is not null) queryParameters.Add(new("fields", parameters.Fields));
var url = BuildUri(ApiEndpoints.Issues.Base, queryParameters);
using var request = new HttpRequestMessage(HttpMethod.Get, url);
configureRequest?.Invoke(request);
return await SendArrayEnvelopeAsync<Issue>(request, cancellationToken).ConfigureAwait(false);
```

The sequence is always:

1. collect the non-null query parameters into an ordered list, or serialize a 3.2 `querystring`
   parameter into the raw query,
2. fill any `{placeholder}` in the route template (`BuildPath`) and escape the values,
3. append the encoded query string and resolve it against the base address (`BuildUri`),
4. add header and cookie parameters to the request,
5. serialize the body, if there is one, as JSON, form data, text or a stream,
6. run the caller's `configureRequest` hook, so it sees the finished URL, headers, cookie and body,
7. `HttpClient.SendAsync` with `ResponseHeadersRead`, then read the body as a string, text or bytes,
8. build an `ApiError` for a non-success status, otherwise deserialize the body, and hand back the
   `ApiResponse` envelope that carries either the data or the error with the status code and headers.

There is no retry policy, no rate limiter, no logging and no telemetry in the client. Those belong
to the `HttpClient` or the DI handler chain you configure around it.

## The constructor and base address

`YouTrackClient` has one constructor and takes an `HttpClient` you own. It never creates one,
never sets a header on it and never disposes it:

| Constructor | Creates `HttpClient` | Sets bearer token | Disposes the client |
| --- | --- | --- | --- |
| `YouTrackClient(HttpClient httpClient)` | no | no — yours must already have it | no |

For the base-address-and-token pair in one call, register through `AddYouTrackApi`, which
configures the typed client's `HttpClient`; the client itself stays a wrapper.

The base address is normalized to end with `/`, because every generated route is relative
(`issues`, `issues/{id}`). Without the slash, `new Uri(baseUri, "issues")` would replace the last
path segment instead of appending to it. The normalizer is:

```csharp
private static Uri NormalizeBaseUri(Uri uri) =>
    uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");
```

That is also why a base URL must include the deployment path: `https://host/api` becomes
`https://host/api/` and then `https://host/api/issues`; `https://host/` becomes
`https://host/issues`, which 404s. `DefaultBaseUrl` is the placeholder from the spec
(`https://youtrack.example.com/api/`), not a working installation.

The constructor takes `BaseAddress` if it is set and falls back to `DefaultBaseUrl` otherwise. The
bearer header is **not** copied or added — it must already be on `DefaultRequestHeaders`, as shown
in [Authentication](Authentication).

The DI registration constructs the client through that constructor inside `AddHttpClient`, so the
factory owns the socket lifetime:

```csharp
services.AddHttpClient<IYouTrackApi, YouTrackClient>(client =>
{
    client.BaseAddress = baseAddress;
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", permanentToken);
});
```

`AddYouTrackApi` sets `baseAddress` verbatim; the trailing-slash normalization happens later, in the
client constructor. It does not add `/api`.

## URL construction

`BuildUri` appends query pairs and escapes both the key and the value with
`Uri.EscapeDataString`:

```csharp
builder.Append(Uri.EscapeDataString(query[index].Key));
builder.Append('=');
builder.Append(Uri.EscapeDataString(query[index].Value ?? string.Empty));
```

Consequences you can rely on:

* `$skip` and `$top` reach the wire as `%24skip` and `%24top`; `$` is not special in a query value
  but escaping it is harmless and keeps the string unambiguous.
* A `fields` selector such as `$type,id` becomes `%24type%2Cid`.
* A space in an issue id becomes `%20`; a `/` becomes `%2F` before it ever reaches `Uri`, so path
  parameters cannot change the route.
* `Uri.ToString()` decodes those escapes for display; log and assert with `AbsoluteUri`.

A parameter the document marks `allowReserved` is escaped by `ReservedQueryValue` instead: the
RFC 3986 reserved characters `: / ? [ ] @ ! $ ' ( ) * , ;` stay literal, while `&`, `=`, `+` and
`#` — the four that would end the pair or the query — and everything outside the reserved set still
take their `%` form. The generated method names those parameters in a `BuildUriReserved(...)` call,
so the query list itself stays a plain `KeyValuePair` sequence.

Path values are escaped by the generated method, then `BuildPath` substitutes them in placeholder
order:

```csharp
public const string ByIdAttachments = Base + "/{id}/attachments";
// ...
BuildUri(BuildPath(ApiEndpoints.Issues.ByIdAttachments, Uri.EscapeDataString(id)), queryParameters)
```

`BuildPath` is deliberately strict: an unmatched `{` or a placeholder with no value throws
`FormatException` instead of producing a wrong URL. That is a generator bug signal, not a runtime
condition you should catch.

Collection operations send `$skip` and `$top` only when the nullable arguments are set. Passing `0`
is different from omitting them: `0` is sent as `$skip=0`; omitting leaves the parameter out and
lets the server choose. Booleans are written as lowercase `true`/`false`, and numbers use
`CultureInfo.InvariantCulture`, so a machine with a comma decimal separator cannot corrupt a query.

A 3.2 `querystring` parameter replaces the individual query parameters. A string value is appended
as written; an object value is encoded with `FormQueryString` (`+` for spaces) for
`application/x-www-form-urlencoded`, or `JsonQueryString` for JSON. Header parameters are added with
`TryAddWithoutValidation`, arrays comma-joined; cookie parameters are collected into one `Cookie`
header. Neither headers nor cookies are percent-encoded, because their quoting rules are not the
URL's. `Accept`, `Content-Type` and `Authorization` header parameters are ignored so the transport
keeps ownership of them.

## Field selectors

YouTrack returns only requested fields, so every generated method carries the spec's default
selector. The generator copies the spec's `fields` default into the signature — or onto the
`Fields` member of the `<Operation>Parameters` record when the operation carries four or more query
and header parameters; the client itself has no opinion about it.

That produces three distinct calls:

```csharp
// embedded default selector
await api.GetIssuesAsync(new GetIssuesParameters { Query = "project: DEMO" });
// narrower
await api.GetIssuesAsync(new GetIssuesParameters { Query = "project: DEMO", Fields = "id,summary" });
// no selector at all
await api.GetIssuesAsync(new GetIssuesParameters { Query = "project: DEMO", Fields = null });
```

`Fields = null` sends no `fields` parameter; the server applies its own default, which may differ
from the spec's. The embedded default is a snapshot of the spec, not a guarantee that a new server
version returns the same members.

## JSON

One static `JsonSerializerOptions` instance is shared by every call:

```csharp
new JsonSerializerOptions
{
    TypeInfoResolver = YouTrackJsonContext.Default,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
}
```

* **The metadata is generated.** `Features/Shared/YouTrackJsonContext.cs` is a
  `JsonSerializerContext` listing every model the client reads or writes, the `List<T>` of each, and
  `JsonElement` for bodies and responses left raw. Every serializer call passes
  `YouTrackJson.TypeInfo<T>()`, which asks the context for the metadata the options configure, so a
  trimmed or AOT-published build never resolves a model by reflection; a type the context does not
  list throws `NotSupportedException` instead of falling back. Both package projects set
  `IsTrimmable` and `IsAotCompatible`, so the trim and AOT analyzers check every build rather than
  only a consumer's trimmed publish.
```

* **Reads are case-insensitive.** `IdReadable` and `idReadable` both bind.
* **Nulls are not written.** A model with fifty nullable properties sends only the ones you set,
  which is what makes `new Issue { Project = ..., Summary = ... }` a minimal valid body. It also
  means you cannot clear a field by setting it to `null` through a POST body.
* **Comments and trailing commas are tolerated** on read, because YouTrack exports and fixtures
  occasionally contain them.
* **No naming policy is configured.** Wire names are fixed by `[JsonPropertyName]` on the generated
  properties, so renaming the C# property is a source-breaking change but not a wire change.
* **`$type` is not a normal property on discriminated roots.** The converter owns it; see
  [Polymorphism](Polymorphism).

`JsonBody<T>` serializes with the metadata for `T` into a `StringContent` with `application/json`
and UTF-8. The body is materialized as a string before sending, so a large body is held in memory
once in addition to the `HttpClient` buffer.

The generator picks the body writer from the selected media type: `FormBody<T>` for
`application/x-www-form-urlencoded` (object properties, arrays repeated), `StringContent` with the
declared type for `text/*` and other textual types, and `StreamContent` for
`application/octet-stream`. Multipart bodies are still the YouTrack attachment shape: one `files[0]`
part built from the `Stream` and file-name arguments.

## Discriminator handling

The generated models use `System.Text.Json`'s own polymorphism: a union base carries
`[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]` and one `[JsonDerivedType]` per schema in
the hierarchy, the base included. No converter is installed and no attribute is read by reflection.

`YouTrackJson.Options` adds the one setting the wire format needs:

```csharp
AllowOutOfOrderMetadataProperties = true,
```

Without it the built-in support insists the discriminator be the first property, and YouTrack writes
it late (see [Polymorphism](Polymorphism) for the live failure that motivates the setting).

Two limitations follow from the design:

* A property typed as a base class dispatches on its `$type`; a property typed `JsonElement?` stays
  raw JSON.
* An unrecognized `$type` value throws `JsonException` instead of falling back to the declared type.

## Responses and failures

`SendAndReadAsync` disposes the `HttpResponseMessage` after reading the body as a string. It then
builds an `ApiError` for any non-success status instead of throwing:

```csharp
return response.IsSuccessStatusCode
    ? new ResponseEnvelope(payload, response.StatusCode, headers, Error: null)
    : new ResponseEnvelope(payload, response.StatusCode, headers,
        ApiError.Read(response.StatusCode, request.RequestUri, payload));
```

`ApiError` carries the status code, the full request URI, the raw body and that body parsed as a
`JsonElement` (`Content`), so YouTrack's `error` and `error_description` are readable without a
second parse. `ApiResponse<T>.Data` throws `InvalidOperationException` when `Error` is set, which is
the one failure that is not a value.

Status handling is entirely status-code based. There is no special case for `401` (no re-auth), for
`429` (no backoff), or for `5xx` (no retry). A cancelled request throws
`OperationCanceledException` from `HttpClient` and is not turned into an envelope.

Non-JSON responses take a parallel path: `SendTextEnvelopeAsync` returns the body as a string and
`SendBytesEnvelopeAsync` reads it as a byte array, each inside the same `ApiResponse` envelope. Both
also build an `ApiError` rather than throwing; the bytes path does not decode the payload as text
first.

An empty body is tolerated for a collection: `SendArrayEnvelopeAsync<T>` answers an empty list, so a
delete-style `204` or an empty collection never throws a JSON error. A single-object method uses
`SendRequiredEnvelopeAsync<T>`, which throws `InvalidOperationException` when a success carries no
body or deserializes to null, because the signature promises data rather than a null.

There is no streaming API. `ResponseHeadersRead` avoids buffering the response inside `HttpClient`,
but the client then reads the entire content into a string to deserialize it, so peak memory is
roughly the payload size. Attachments are uploaded as streams; downloads are just the `url` on the
attachment model, fetched with your own `HttpClient` if you need the bytes.

## Ownership, lifetime and threading

* The client holds no mutable state: base URI, the `HttpClient` it wraps, and a static serializer
  configuration. Concurrent calls are safe as long as the client is not used after you dispose the
  `HttpClient` underneath it.
* Use one instance per base address/token pair, or let DI manage the typed client. Share one
  `HttpClient` (or let the factory hand them out); creating one per call is the usual
  socket-exhaustion mistake.
* The client implements no disposal: it owns nothing. Wrapping your own `HttpClient` means you own
  its lifetime and its headers.
* The bearer token sits in the `HttpClient`'s `DefaultRequestHeaders`. Rotating a token means a new
  client (or a handler that injects the current token per request).

## Changing behaviour

The split is deliberate: generated files are deleted and rewritten, hand-written files are not.
If a change affects the wire format, URI building, JSON settings, error mapping or DI registration,
edit the hand-written files — `YouTrackClient.cs`, `YouTrackJson.cs`, `Transport/ApiResponse.cs`
and `Transport/ApiError.cs`, plus `YouTrackServiceCollectionExtensions.cs` for registration — and
add a test in `tests/YouTrack.DotNet.Tests`. If it affects method names,
parameters, routes, models or discriminator maps, change the generator and regenerate — see
[Regenerating](Regenerating) for the emitter-to-symptom table.