# Work items

`2` operations generated for the `/workItems` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetWorkItemsAsync` | `GET /workItems` | `parameters: Contracts.GetWorkItemsParameters`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.IssueWorkItem>>` |
| `GetWorkItemsByIdAsync` | `GET /workItems/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.IssueWorkItem>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload.
