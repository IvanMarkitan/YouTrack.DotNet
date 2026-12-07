# Users

`13` operations generated for the `/users` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetUsersAsync` | `GET /users` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.User>>` |
| `PostUsersAsync` | `POST /users` | `body: Contracts.UserRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.User>` |
| `GetUsersMeAsync` | `GET /users/me` | `fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Me>` |
| `GetUsersByIdAsync` | `GET /users/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.User>` |
| `PostUsersByIdAsync` | `POST /users/{id}` | `id: string`<br>`body: Contracts.UserRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.User>` |
| `GetUsersByIdProfilesGeneralAsync` | `GET /users/{id}/profiles/general` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.GeneralUserProfile>` |
| `PostUsersByIdProfilesGeneralAsync` | `POST /users/{id}/profiles/general` | `id: string`<br>`body: Contracts.GeneralUserProfileRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.GeneralUserProfile>` |
| `GetUsersByIdProfilesNotificationsAsync` | `GET /users/{id}/profiles/notifications` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.NotificationsUserProfile>` |
| `PostUsersByIdProfilesNotificationsAsync` | `POST /users/{id}/profiles/notifications` | `id: string`<br>`body: Contracts.NotificationsUserProfileRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.NotificationsUserProfile>` |
| `GetUsersByIdProfilesTimetrackingAsync` | `GET /users/{id}/profiles/timetracking` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.TimeTrackingUserProfile>` |
| `PostUsersByIdProfilesTimetrackingAsync` | `POST /users/{id}/profiles/timetracking` | `id: string`<br>`body: Contracts.TimeTrackingUserProfileRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.TimeTrackingUserProfile>` |
| `GetUsersByIdSavedQueriesAsync` | `GET /users/{id}/savedQueries` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.SavedQuery>>` |
| `GetUsersByIdTagsAsync` | `GET /users/{id}/tags` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.Tag>>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
