# Activities page

`1` operation generated for the `/activitiesPage` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetActivitiesPageAsync` | `GET /activitiesPage` | `categories: string?`<br>`reverse: bool?`<br>`start: string?`<br>`end: string?`<br>`author: string?`<br>`issueQuery: string?`<br>`cursor: string?`<br>`activityId: string?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.ActivityCursorPage` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload.
