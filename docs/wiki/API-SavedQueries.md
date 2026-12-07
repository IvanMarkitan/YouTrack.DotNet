# Saved queries

`5` operations generated for the `/savedQueries` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetSavedQueriesAsync` | `GET /savedQueries` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.SavedQuery>>` |
| `PostSavedQueriesAsync` | `POST /savedQueries` | `body: Contracts.SavedQueryRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.SavedQuery>` |
| `DeleteSavedQueriesByIdAsync` | `DELETE /savedQueries/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `ApiResponse` |
| `GetSavedQueriesByIdAsync` | `GET /savedQueries/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.SavedQuery>` |
| `PostSavedQueriesByIdAsync` | `POST /savedQueries/{id}` | `id: string`<br>`body: Contracts.SavedQueryRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.SavedQuery>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
