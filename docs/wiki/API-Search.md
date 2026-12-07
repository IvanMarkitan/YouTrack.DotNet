# Search

`1` operation generated for the `/search` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `PostSearchAssistAsync` | `POST /search/assist` | `body: Contracts.SearchSuggestionsRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.SearchSuggestions>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload.
