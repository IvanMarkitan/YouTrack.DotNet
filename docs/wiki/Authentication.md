# Authentication

YouTrack authenticates REST clients with a **permanent token** sent as
`Authorization: Bearer <token>`. The client does not implement login, OAuth, or token refresh.

## Creating a token

In YouTrack: avatar → **Profile** → **Account Security** → **New token**. Give it the scope the
calls need (read-only is enough for `GET` operations), copy it once, and store it somewhere other
than the repository.

## Passing it to the client

```csharp
var token = Environment.GetEnvironmentVariable("YOUTRACK_TOKEN")
    ?? throw new InvalidOperationException("YOUTRACK_TOKEN is not set");

using var client = new YouTrackClient("https://youtrack.example.com/api", token);
```

The constructor validates both arguments, sets `HttpClient.BaseAddress`, and adds the Bearer
header to `DefaultRequestHeaders`, so every request carries it without further work.

If you already have an `HttpClient` with the header configured, use the other constructor:

```csharp
var http = new HttpClient { BaseAddress = new Uri("https://youtrack.example.com/api/") };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

using var client = new YouTrackClient(http);   // does not dispose http
```

## Registering with dependency injection

`AddYouTrackApi` registers `IYouTrackApi` as a typed client with the bearer header already
configured:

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

An invalid or expired token produces `401 Unauthorized`, surfaced as
[`YouTrackApiException`](Troubleshooting#reading-errors) with `StatusCode == HttpStatusCode.Unauthorized`
and YouTrack's message in `ResponseBody` — typically
`{"error":"Unauthorized","error_description":"..."}`.

A valid token without permission for the resource produces `403 Forbidden` instead. Both are
configuration problems: check the token's scope before suspecting the client.

`GET /users/me` is the cheapest way to confirm credentials:

```csharp
var me = await client.GetUsersMeAsync(fields: "id,login");
```