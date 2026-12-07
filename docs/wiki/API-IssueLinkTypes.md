# Issue link types

`5` operations generated for the `/issueLinkTypes` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetIssueLinkTypesAsync` | `GET /issueLinkTypes` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.IssueLinkType>>` |
| `PostIssueLinkTypesAsync` | `POST /issueLinkTypes` | `body: Contracts.IssueLinkTypeRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.IssueLinkType>` |
| `DeleteIssueLinkTypesByIdAsync` | `DELETE /issueLinkTypes/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `ApiResponse` |
| `GetIssueLinkTypesByIdAsync` | `GET /issueLinkTypes/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.IssueLinkType>` |
| `PostIssueLinkTypesByIdAsync` | `POST /issueLinkTypes/{id}` | `id: string`<br>`body: Contracts.IssueLinkTypeRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.IssueLinkType>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
