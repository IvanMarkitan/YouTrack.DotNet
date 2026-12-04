# Issue link types

`5` operations generated for the `/issueLinkTypes` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetIssueLinkTypesAsync` | `GET /issueLinkTypes` | `fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<IssueLinkType>` |
| `PostIssueLinkTypesAsync` | `POST /issueLinkTypes` | `body: IssueLinkType`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `IssueLinkType` |
| `DeleteIssueLinkTypesByIdAsync` | `DELETE /issueLinkTypes/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetIssueLinkTypesByIdAsync` | `GET /issueLinkTypes/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `IssueLinkType` |
| `PostIssueLinkTypesByIdAsync` | `POST /issueLinkTypes/{id}` | `id: string`<br>`body: IssueLinkType`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `IssueLinkType` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
