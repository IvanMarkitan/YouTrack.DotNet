# API reference

`YouTrackClient` implements `IYouTrackApi` and exposes **281 operations across 18 resource groups**, one vertical slice per group under `src/YouTrack.DotNet/Features/<Group>/`. Each slice holds the group's `YouTrackClient` partial, its route constants and its `IYouTrackApi` members. Each method is named after its HTTP verb plus the path segments; a path parameter `{id}` becomes `ById`. The matching route template lives on `ApiEndpoints.<Group>`.

| Group | Operations | Covers |
| --- | --- | --- |
| [Activities](API-Activities) | 2 | `/activities` |
| [Activities page](API-ActivitiesPage) | 1 | `/activitiesPage` |
| [Admin](API-Admin) | 137 | `/admin` |
| [Agile boards](API-Agiles) | 10 | `/agiles` |
| [Knowledge base articles](API-Articles) | 29 | `/articles` |
| [Assigned roles](API-AssignedRoles) | 4 | `/assignedRoles` |
| [Commands](API-Commands) | 2 | `/commands` |
| [User groups](API-Groups) | 9 | `/groups` |
| [Issue link types](API-IssueLinkTypes) | 5 | `/issueLinkTypes` |
| [Issues](API-Issues) | 48 | `/issues` |
| [Issues getter](API-IssuesGetter) | 1 | `/issuesGetter` |
| [Permissions](API-Permissions) | 1 | `/permissions` |
| [Roles](API-Roles) | 5 | `/roles` |
| [Saved queries](API-SavedQueries) | 5 | `/savedQueries` |
| [Search](API-Search) | 1 | `/search` |
| [Tags](API-Tags) | 6 | `/tags` |
| [Users](API-Users) | 13 | `/users` |
| [Work items](API-WorkItems) | 2 | `/workItems` |

Every method takes an optional `Action<HttpRequestMessage>? configureRequest` hook and then an optional `CancellationToken`, answers an `ApiResponse` envelope carrying the body or an `ApiError` with its status code and headers, and sends through the shared `HttpClient`. A non-success status does not throw: the envelope carries [`ApiError`](Troubleshooting#reading-errors) and `IsSuccess` is false.
