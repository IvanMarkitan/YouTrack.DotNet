# Users

`13` operations generated for the `/users` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetUsersAsync` | `GET /users` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<User>` |
| `PostUsersAsync` | `POST /users` | `body: User`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `User` |
| `GetUsersByIdAsync` | `GET /users/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `User` |
| `PostUsersByIdAsync` | `POST /users/{id}` | `id: string`<br>`body: User`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `User` |
| `GetUsersByIdProfilesGeneralAsync` | `GET /users/{id}/profiles/general` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `GeneralUserProfile` |
| `PostUsersByIdProfilesGeneralAsync` | `POST /users/{id}/profiles/general` | `id: string`<br>`body: GeneralUserProfile`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `GeneralUserProfile` |
| `GetUsersByIdProfilesNotificationsAsync` | `GET /users/{id}/profiles/notifications` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `NotificationsUserProfile` |
| `PostUsersByIdProfilesNotificationsAsync` | `POST /users/{id}/profiles/notifications` | `id: string`<br>`body: NotificationsUserProfile`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `NotificationsUserProfile` |
| `GetUsersByIdProfilesTimetrackingAsync` | `GET /users/{id}/profiles/timetracking` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `TimeTrackingUserProfile` |
| `PostUsersByIdProfilesTimetrackingAsync` | `POST /users/{id}/profiles/timetracking` | `id: string`<br>`body: TimeTrackingUserProfile`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `TimeTrackingUserProfile` |
| `GetUsersByIdSavedQueriesAsync` | `GET /users/{id}/savedQueries` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<SavedQuery>` |
| `GetUsersByIdTagsAsync` | `GET /users/{id}/tags` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Tag>` |
| `GetUsersMeAsync` | `GET /users/me` | `fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Me` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
