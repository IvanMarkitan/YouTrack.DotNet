# Agile boards

`10` operations generated for the `/agiles` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetAgilesAsync` | `GET /agiles` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.Agile>>` |
| `PostAgilesAsync` | `POST /agiles` | `body: Contracts.AgileRequest?`<br>`template: string?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Agile>` |
| `DeleteAgilesByIdAsync` | `DELETE /agiles/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `ApiResponse` |
| `GetAgilesByIdAsync` | `GET /agiles/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Agile>` |
| `PostAgilesByIdAsync` | `POST /agiles/{id}` | `id: string`<br>`body: Contracts.AgileRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Agile>` |
| `GetAgilesByIdSprintsAsync` | `GET /agiles/{id}/sprints` | `id: string`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.Sprint>>` |
| `PostAgilesByIdSprintsAsync` | `POST /agiles/{id}/sprints` | `id: string`<br>`body: Contracts.SprintRequest?`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Sprint>` |
| `DeleteAgilesByIdSprintsBySprintIdAsync` | `DELETE /agiles/{id}/sprints/{sprintId}` | `id: string`<br>`sprintId: string`<br>`cancellationToken: CancellationToken` | `ApiResponse` |
| `GetAgilesByIdSprintsBySprintIdAsync` | `GET /agiles/{id}/sprints/{sprintId}` | `id: string`<br>`sprintId: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Sprint>` |
| `PostAgilesByIdSprintsBySprintIdAsync` | `POST /agiles/{id}/sprints/{sprintId}` | `id: string`<br>`sprintId: string`<br>`body: Contracts.SprintRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Sprint>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
