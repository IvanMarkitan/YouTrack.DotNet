# Tags

`6` operations generated for the `/tags` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `GetTagsAsync` | `GET /tags` | `parameters: Contracts.GetTagsParameters`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.Tag>>` |
| `PostTagsAsync` | `POST /tags` | `body: Contracts.TagRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Tag>` |
| `DeleteTagsByIdAsync` | `DELETE /tags/{id}` | `id: string`<br>`cancellationToken: CancellationToken` | `ApiResponse` |
| `GetTagsByIdAsync` | `GET /tags/{id}` | `id: string`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Tag>` |
| `PostTagsByIdAsync` | `POST /tags/{id}` | `id: string`<br>`body: Contracts.TagRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.Tag>` |
| `GetTagsByIdIssuesAsync` | `GET /tags/{id}/issues` | `id: string`<br>`parameters: Contracts.GetTagsByIdIssuesParameters`<br>`cancellationToken: CancellationToken` | `ApiResponse<IReadOnlyList<Contracts.Issue>>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload.
