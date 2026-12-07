# User groups

`9` operations generated for the `/groups` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetGroupsAsync` | `GET /groups` | `parameters: Contracts.GetGroupsParameters`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.UserGroup>>` |
| `PostGroupsAsync` | `POST /groups` | `body: Contracts.UserGroupRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.UserGroup>` |
| `DeleteGroupsByIdAsync` | `DELETE /groups/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `ApiResponse` |
| `GetGroupsByIdAsync` | `GET /groups/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.UserGroup>` |
| `PostGroupsByIdAsync` | `POST /groups/{id}` | `id: string`<br>`body: Contracts.UserGroupRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.UserGroup>` |
| `GetGroupsByIdOwnUsersAsync` | `GET /groups/{id}/ownUsers` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.User>>` |
| `PostGroupsByIdOwnUsersByUserIdAsync` | `POST /groups/{id}/ownUsers/{userId}` | `id: string`<br>`userId: string`<br>`body: Contracts.UserRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.User>` |
| `GetGroupsByIdSubGroupsAsync` | `GET /groups/{id}/subGroups` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.NestedGroup>>` |
| `GetGroupsByIdUsersAsync` | `GET /groups/{id}/users` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.User>>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
