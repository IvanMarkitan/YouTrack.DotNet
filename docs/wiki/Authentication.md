# Authentication

YouTrack authenticates REST clients with a **permanent token** sent as
`Authorization: Bearer <token>`. The client does not implement login, OAuth, or token refresh.

## Creating a token

In YouTrack: avatar → **Profile** → **Account Security** → **New token**. Give it the scope the
calls need (read-only is enough for `GET` operations), copy it once, and store it somewhere other
than the repository.

## Passing it to the client

The client wraps an `HttpClient` you own, so the header goes on that client:

```csharp
var token = Environment.GetEnvironmentVariable("YOUTRACK_TOKEN")
    ?? throw new InvalidOperationException("YOUTRACK_TOKEN is not set");

var http = new HttpClient { BaseAddress = new Uri("https://youtrack.example.com/api/") };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

var client = new YouTrackClient(http);
```

Every request then carries the header without further work. The client copies nothing and
disposes nothing: `http` stays yours, and the base address is normalized to end with `/`.

## Registering with dependency injection

`AddYouTrackApi` takes the base address and the token in one call and registers `IYouTrackApi` as
a typed client with the bearer header already configured — this is the replacement for the old
base-URL-and-token constructor:

```csharp
services.AddYouTrackApi(new Uri("https://youtrack.example.com/api"), token);
```

The token is captured by the typed-client configuration, so rotating it at runtime means rebuilding
the provider or configuring a handler that reads the current value.

## Handling secrets

* Never commit a token. The spec export in this repository is sanitized for exactly this reason —
  raw YouTrack OpenAPI exports can embed a permanent token.
* Prefer user secrets, environment variables, or a vault over `appsettings.json` in source control.
* The client never logs request headers, so a token does not leak through its own diagnostics.
  If you enable `HttpClient` logging, redact `Authorization` yourself.

## What failure looks like

An invalid or expired token produces `401 Unauthorized`, returned as a failed envelope whose
`Error.StatusCode` is `HttpStatusCode.Unauthorized` and whose `Error.Body` holds YouTrack's message
— typically `{"error":"Unauthorized","error_description":"..."}`.

A valid token without permission for the resource produces `403 Forbidden` instead. Both are
configuration problems: check the token's scope before suspecting the client.

`GET /users/me` is the cheapest way to confirm credentials:

```csharp
var me = await client.GetUsersMeAsync(fields: "id,login");
```