# User groups

`9` operations generated for the `/groups` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetGroupsAsync` | `GET /groups` | `query: string?`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<UserGroup>` |
| `PostGroupsAsync` | `POST /groups` | `body: UserGroup`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `UserGroup` |
| `DeleteGroupsByIdAsync` | `DELETE /groups/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetGroupsByIdAsync` | `GET /groups/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `UserGroup` |
| `PostGroupsByIdAsync` | `POST /groups/{id}` | `id: string`<br>`body: UserGroup`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `UserGroup` |
| `GetGroupsByIdOwnUsersAsync` | `GET /groups/{id}/ownUsers` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<User>` |
| `PostGroupsByIdOwnUsersByUserIdAsync` | `POST /groups/{id}/ownUsers/{userId}` | `id: string`<br>`userId: string`<br>`body: User`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `User` |
| `GetGroupsByIdSubGroupsAsync` | `GET /groups/{id}/subGroups` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<NestedGroup>` |
| `GetGroupsByIdUsersAsync` | `GET /groups/{id}/users` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<User>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
