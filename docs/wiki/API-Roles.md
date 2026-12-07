# Roles

`5` operations generated for the `/roles` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetRolesAsync` | `GET /roles` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.Role>>` |
| `PostRolesAsync` | `POST /roles` | `body: Contracts.RoleRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Role>` |
| `DeleteRolesByIdAsync` | `DELETE /roles/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `ApiResponse` |
| `GetRolesByIdAsync` | `GET /roles/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Role>` |
| `PostRolesByIdAsync` | `POST /roles/{id}` | `id: string`<br>`body: Contracts.RoleRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Role>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
