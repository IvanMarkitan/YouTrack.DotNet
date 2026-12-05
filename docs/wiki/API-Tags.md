# Tags

`6` operations generated for the `/tags` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetTagsAsync` | `GET /tags` | `query: string?`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.Tag>` |
| `PostTagsAsync` | `POST /tags` | `body: Contracts.Tag`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Tag` |
| `DeleteTagsByIdAsync` | `DELETE /tags/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `void` |
| `GetTagsByIdAsync` | `GET /tags/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Tag` |
| `PostTagsByIdAsync` | `POST /tags/{id}` | `id: string`<br>`body: Contracts.Tag`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.Tag` |
| `GetTagsByIdIssuesAsync` | `GET /tags/{id}/issues` | `id: string`<br>`customFields: string?`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.Issue>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
