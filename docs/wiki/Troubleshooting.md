# Troubleshooting

## Reading errors

Every non-success response throws `YouTrackApiException`:

```csharp
try
{
    var issue = await client.GetIssuesByIdAsync("DEMO-404");
}
catch (YouTrackApiException ex)
{
    Console.WriteLine($"{ex.StatusCode} for {ex.RequestUri}");
    Console.WriteLine(ex.ResponseBody);   // YouTrack's own message
}
```

`StatusCode`, `RequestUri` and `ResponseBody` are the three members you need. The message on the
exception is a one-line summary; parse `ResponseBody` for details (`error`,
`error_description`).

| Status | Usual cause |
| --- | --- |
| `401 Unauthorized` | missing, revoked or mistyped token |
| `403 Forbidden` | token exists but lacks the permission or the resource scope |
| `404 Not Found` | wrong issue id, project id, or a base URL pointing at the wrong instance |
| `400 Bad Request` | body does not satisfy a required property; read `ResponseBody` |
| `500` / `502` | server-side; retrying the same call rarely helps |

## The client returns an empty list

* The response body was empty or whitespace — `SendAsync<T>` returns `default` and collection
  methods turn that into `Array.Empty<T>()`.
* Your `fields` selector did not include the collection itself. Selecting `$type,id` on
  `GET /issues` returns objects with only those members, not nested collections.
* The query filtered everything out. A query that names an unknown project matches nothing rather
  than failing.

## Properties are null after deserialization

* **Not requested.** YouTrack returns only selected fields; if `fields` omitted it, it is null.
* **Requested but named differently.** Wire names are fixed by `[JsonPropertyName]`, for example
  `idReadable` and `$type`; use the generated property names, not guesses.
* **Untyped schema.** Some properties are `JsonElement?`; call `.Value` and navigate manually.

## `JsonException` about a metadata property

```
The metadata property is either not supported by the type or is not the first property
in the deserialized JSON object.
```

This means a model is using `System.Text.Json`'s built-in polymorphism, which requires `$type`
first. The generated client does not use it — see [Polymorphism](Polymorphism). If you see this,
the generated files are stale or were edited: regenerate.

## URLs look wrong when debugging

`Uri.ToString()` decodes escaped characters for display, so `%20` shows as a space and `%24skip`
as `$skip`. Assert and log with `AbsoluteUri`; the wire form is correct either way.

## `404` on every call

Check the base URL. The API root already contains the deployment path:

| Base URL | Result |
| --- | --- |
| `https://host/api` | correct — normalized to `https://host/api/` |
| `https://host/api/api` | `404`, path doubled |
| `https://host/` | `404`, `api` segment missing |

`AddYouTrackApi` takes the same API root and sets it verbatim; it only relies on the client's
trailing-slash normalization. `SampleSettings.NormalizeApiRoot` in the sample turns a server root
into `/api/` before the client is registered.

## Upload fails or sends the wrong file name

Only `PostIssuesByIdAttachmentsAsync` is multipart. It posts the stream as `files[0]` with the
`fileName` you pass:

```csharp
await using var stream = File.OpenRead(path);
await client.PostIssuesByIdAttachmentsAsync("DEMO-1", stream, Path.GetFileName(path));
```

The stream is not disposed by the client — the `await using` is yours.

## Cancellation and timeouts

`HttpClient`'s default timeout (100 s) still applies when you wrap your own client. Pass a
`CancellationToken` for shorter deadlines; a cancelled request surfaces as
`OperationCanceledException`, not `YouTrackApiException`.

## A call is unexpectedly slow

Collection endpoints honour `fields`; a broad selector over a large project is the common cause.
Narrow the selector (`fields: "$type,id,idReadable,summary"`) and page with `skip`/`top`.