# Activities

`2` operations generated for the `/activities` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetActivitiesAsync` | `GET /activities` | `categories: string?`<br>`reverse: bool?`<br>`start: string?`<br>`end: string?`<br>`author: string?`<br>`issueQuery: string?`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.ActivityItem>` |
| `GetActivitiesByIdAsync` | `GET /activities/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.ActivityItem` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
