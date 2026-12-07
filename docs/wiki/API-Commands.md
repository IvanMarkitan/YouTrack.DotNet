# Commands

`2` operations generated for the `/commands` part of the API. Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on the [`IYouTrackApi`](Getting-Started#the-api-interface) interface.

Back to the [API reference index](API-Reference).

| Method | HTTP | Parameters | Returns |
| --- | --- | --- | --- |
| `PostCommandsAsync` | `POST /commands` | `body: Contracts.CommandListRequest?`<br>`muteUpdateNotifications: bool?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.CommandList>` |
| `PostCommandsAssistAsync` | `POST /commands/assist` | `body: Contracts.CommandListRequest?`<br>`fields: string? = <spec selector>`<br>`cancellationToken: CancellationToken` | `ApiResponse<Contracts.CommandList>` |

Omit `fields` to use the selector embedded from the spec; pass your own to request a narrower or wider payload.
