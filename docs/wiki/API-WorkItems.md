# Work items

`2` operations generated for the `/workItems` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetWorkItemsAsync` | `GET /workItems` | `query: string?`<br>`startDate: string?`<br>`endDate: string?`<br>`start: long?`<br>`end: long?`<br>`createdStart: long?`<br>`createdEnd: long?`<br>`updatedStart: long?`<br>`updatedEnd: long?`<br>`author: string?`<br>`creator: string?`<br>`fields: string? = <spec selector>`<br>`skip: int?`<br>`top: int?`<br>`cancellationToken: CancellationToken` | `IReadOnlyList<Contracts.IssueWorkItem>` |
| `GetWorkItemsByIdAsync` | `GET /workItems/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `Contracts.IssueWorkItem` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload. `skip` and `top` are sent as `$skip` and `$top`, and only when set.
