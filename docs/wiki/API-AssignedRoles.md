# Assigned roles

`4` operations generated for the `/assignedRoles` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetAssignedRolesAsync` | `GET /assignedRoles` | `query: string?`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.AssignedRole>` |
| `DeleteAssignedRolesByIdAsync` | `DELETE /assignedRoles/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetAssignedRolesByIdAsync` | `GET /assignedRoles/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.AssignedRole` |
| `PostAssignedRolesByIdAsync` | `POST /assignedRoles/{id}` | `id: string`<br>`body: Contracts.AssignedRole`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.AssignedRole` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
