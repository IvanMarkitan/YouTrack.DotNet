# Assigned roles

`4` operations generated for the `/assignedRoles` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetAssignedRolesAsync` | `GET /assignedRoles` | `parameters: Contracts.GetAssignedRolesParameters`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.AssignedRole>>` |
| `DeleteAssignedRolesByIdAsync` | `DELETE /assignedRoles/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `ApiResponse` |
| `GetAssignedRolesByIdAsync` | `GET /assignedRoles/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.AssignedRole>` |
| `PostAssignedRolesByIdAsync` | `POST /assignedRoles/{id}` | `id: string`<br>`body: Contracts.AssignedRoleRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.AssignedRole>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload.
