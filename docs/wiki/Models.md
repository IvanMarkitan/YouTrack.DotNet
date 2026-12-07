# Models

All **293** schemas of the OpenAPI document are emitted as `public partial record` declarations in the `YouTrack.DotNet.Contracts` namespace, one file per type (`src/YouTrack.DotNet.Contracts/Models/<Domain>/<Name>.cs`), grouped into domain folders. Properties are `get; init;` — a required writable one also carries `required`, an optional one is nullable — and carry `[JsonPropertyName]`, so wire names such as `idReadable` or `$type` do not depend on a naming policy.

Three spec features shape the output:

* `allOf` with a single `$ref` becomes C# inheritance — the child class declares only its own properties, so inherited members are set through the base type.
* A schema with a discriminator and descendants is marked [`[JsonPolymorphic]`](Polymorphism) with one `[JsonDerivedType]` per schema in the hierarchy, and its *own* `$type` property is dropped, because `System.Text.Json` owns that member.
* `readOnly`, `writeOnly` and `enum` annotations are documented in `<remarks>`; they are not enforced at runtime, so a read-only property is still settable and simply ignored by the server, and a write-only one is still sent in a request and read from a response.

`JsonElement?` appears where the spec leaves a property untyped, for example `ActivityItem.added`. `List<T>?` appears for arrays. A required reference property is non-nullable and initialized with `default!`; everything else is nullable.

An operation that carries four or more query and header parameters takes one `public sealed record <Operation>Parameters` instead of a flat signature, written to `Models/Requests/` beside the inline request bodies. The record is a request type the caller fills in, not a schema of the document, so it is listed below the model table.

| Model | Domain | Base class | Discriminator |
| --- | --- | --- | --- |
| `AccessScope` | `Roles` | — | `$type` (3 subtypes) |
| `ActivityCategory` | `Activities` | — | — |
| `ActivityCursorPage` | `Responses` | — | — |
| `ActivityItem` | `Responses` | — | `$type` (27 subtypes) |
| `Agile` | `Agiles` | — | — |
| `AgileColumn` | `Agiles` | — | — |
| `AgileColumnFieldValue` | `Agiles` | `DatabaseAttributeValue` | — |
| `AgileRequest` | `Requests` | — | — |
| `AgileSharingSettings` | `Agiles` | — | — |
| `AgileStatus` | `Agiles` | — | — |
| `AllUsersGroup` | `Groups` | `UserGroup` | — |
| `AppearanceSettings` | `Settings` | — | — |
| `AppearanceSettingsRequest` | `Requests` | — | — |
| `Article` | `Articles` | `BaseArticle` | — |
| `ArticleAttachment` | `Articles` | — | — |
| `ArticleAttachmentRequest` | `Requests` | — | — |
| `ArticleComment` | `Articles` | — | — |
| `ArticleCommentRequest` | `Requests` | — | — |
| `ArticleRequest` | `Requests` | `BaseArticleRequest` | — |
| `AssignedRole` | `Roles` | — | — |
| `AssignedRoleRequest` | `Requests` | — | — |
| `AttachmentActivityItem` | `Activities` | `CreatedDeletedActivityItem` | — |
| `AttributeBasedSwimlaneSettings` | `Agiles` | `SwimlaneSettings` | — |
| `BackupError` | `Admin` | — | — |
| `BackupFile` | `Responses` | — | — |
| `BackupStatus` | `Responses` | — | — |
| `BaseArticle` | `Articles` | — | `$type` (1 subtypes) |
| `BaseArticleRequest` | `Requests` | — | `$type` (1 subtypes) |
| `BaseBundle` | `Bundles` | `Bundle` | `$type` (5 subtypes) |
| `BaseBundleRequest` | `Requests` | `BundleRequest` | `$type` (5 subtypes) |
| `BaseWorkItem` | `WorkItems` | — | `$type` (1 subtypes) |
| `BaseWorkItemRequest` | `Requests` | — | `$type` (1 subtypes) |
| `BitBucketChangesProcessor` | `Vcs` | `VcsHostingChangesProcessor` | — |
| `BitBucketServer` | `Vcs` | `VcsHostingServer` | — |
| `BitbucketStandaloneChangesProcessor` | `Vcs` | `VcsHostingChangesProcessor` | — |
| `BitbucketStandaloneServer` | `Vcs` | `VcsHostingServer` | — |
| `BuildBundle` | `Bundles` | `BaseBundle` | — |
| `BuildBundleCustomFieldDefaults` | `CustomFields` | `BundleCustomFieldDefaults` | — |
| `BuildBundleElement` | `Bundles` | `BundleElement` | — |
| `BuildBundleElementRequest` | `Requests` | `BundleElementRequest` | — |
| `BuildBundleRequest` | `Requests` | `BaseBundleRequest` | — |
| `BuildProjectCustomField` | `CustomFields` | `BundleProjectCustomField` | — |
| `Bundle` | `Bundles` | — | `$type` (7 subtypes) |
| `BundleCustomFieldDefaults` | `CustomFields` | `CustomFieldDefaults` | `$type` (5 subtypes) |
| `BundleElement` | `Bundles` | — | `$type` (6 subtypes) |
| `BundleElementRequest` | `Requests` | — | `$type` (6 subtypes) |
| `BundleProjectCustomField` | `CustomFields` | `ProjectCustomField` | `$type` (6 subtypes) |
| `BundleRequest` | `Requests` | — | `$type` (7 subtypes) |
| `ChangesProcessor` | `Vcs` | — | `$type` (10 subtypes) |
| `ColorCoding` | `CustomFields` | — | `$type` (2 subtypes) |
| `ColumnSettings` | `Agiles` | — | — |
| `CommandLimitedVisibility` | `Commands` | `CommandVisibility` | — |
| `CommandList` | `Commands` | — | — |
| `CommandListRequest` | `Requests` | — | — |
| `CommandUnlimitedVisibility` | `Commands` | `CommandVisibility` | — |
| `CommandVisibility` | `Commands` | — | `$type` (2 subtypes) |
| `CommentActivityItem` | `Activities` | `CreatedDeletedActivityItem` | — |
| `CommentAttachmentsActivityItem` | `Activities` | `MultiValueActivityItem` | — |
| `CreatedDeletedActivityItem` | `Activities` | `ActivityItem` | `$type` (6 subtypes) |
| `CustomField` | `CustomFields` | — | — |
| `CustomFieldActivityItem` | `Activities` | `ActivityItem` | `$type` (1 subtypes) |
| `CustomFieldCondition` | `CustomFields` | — | `$type` (1 subtypes) |
| `CustomFieldDefaults` | `CustomFields` | — | `$type` (7 subtypes) |
| `CustomFieldDefaultsRequest` | `Requests` | — | — |
| `CustomFieldRequest` | `Requests` | — | — |
| `CustomFilterField` | `CustomFields` | `FilterField` | — |
| `DatabaseAttributeValue` | `CustomFields` | — | `$type` (2 subtypes) |
| `DatabaseBackupSettings` | `Admin` | — | — |
| `DatabaseBackupSettingsRequest` | `Requests` | — | — |
| `DatabaseMultiValueIssueCustomField` | `CustomFields` | `IssueCustomField` | `$type` (6 subtypes) |
| `DatabaseSingleValueIssueCustomField` | `CustomFields` | `IssueCustomField` | `$type` (8 subtypes) |
| `DateFormatDescriptor` | `Settings` | — | — |
| `DateIssueCustomField` | `CustomFields` | `SimpleIssueCustomField` | — |
| `DuplicateVote` | `Issues` | — | — |
| `DurationValue` | `WorkItems` | — | — |
| `EmailSettings` | `Settings` | — | — |
| `EnumBundle` | `Bundles` | `BaseBundle` | — |
| `EnumBundleCustomFieldDefaults` | `CustomFields` | `BundleCustomFieldDefaults` | — |
| `EnumBundleElement` | `Bundles` | `LocalizableBundleElement` | — |
| `EnumBundleElementRequest` | `Requests` | `LocalizableBundleElementRequest` | — |
| `EnumBundleRequest` | `Requests` | `BaseBundleRequest` | — |
| `EnumProjectCustomField` | `CustomFields` | `BundleProjectCustomField` | — |
| `Event` | `Activities` | — | — |
| `ExternalArticle` | `Articles` | — | — |
| `ExternalIssue` | `Vcs` | — | — |
| `FieldBasedColorCoding` | `CustomFields` | `ColorCoding` | — |
| `FieldBasedCondition` | `CustomFields` | `CustomFieldCondition` | — |
| `FieldStyle` | `CustomFields` | — | — |
| `FieldType` | `CustomFields` | — | — |
| `FilterField` | `CustomFields` | — | `$type` (2 subtypes) |
| `GeneralUserProfile` | `Users` | — | — |
| `GeneralUserProfileRequest` | `Requests` | — | — |
| `GitHubChangesProcessor` | `Vcs` | `VcsHostingChangesProcessor` | — |
| `GitHubServer` | `Vcs` | `VcsHostingServer` | — |
| `GitLabChangesProcessor` | `Vcs` | `VcsHostingChangesProcessor` | — |
| `GitLabServer` | `Vcs` | `VcsHostingServer` | — |
| `GiteaChangesProcessor` | `Vcs` | `VcsHostingChangesProcessor` | — |
| `GiteaServer` | `Vcs` | `VcsHostingServer` | — |
| `GlobalScope` | `Roles` | `AccessScope` | — |
| `GlobalSettings` | `Settings` | — | — |
| `GlobalSettingsRequest` | `Requests` | — | — |
| `GlobalTimeTrackingSettings` | `Responses` | — | — |
| `GogsChangesProcessor` | `Vcs` | `VcsHostingChangesProcessor` | — |
| `GogsServer` | `Vcs` | `VcsHostingServer` | — |
| `GroupProjectCustomField` | `CustomFields` | `ProjectCustomField` | — |
| `Issue` | `Issues` | — | — |
| `IssueAttachment` | `Issues` | — | — |
| `IssueAttachmentRequest` | `Requests` | — | — |
| `IssueBasedSwimlaneSettings` | `Agiles` | `SwimlaneSettings` | — |
| `IssueComment` | `Issues` | — | — |
| `IssueCommentRequest` | `Requests` | — | — |
| `IssueCountResponse` | `Issues` | — | — |
| `IssueCountResponseRequest` | `Requests` | — | — |
| `IssueCreatedActivityItem` | `Activities` | `CreatedDeletedActivityItem` | — |
| `IssueCustomField` | `CustomFields` | — | `$type` (20 subtypes) |
| `IssueCustomFieldRequest` | `Requests` | — | — |
| `IssueFolder` | `Issues` | — | `$type` (6 subtypes) |
| `IssueFolderRequest` | `Requests` | — | `$type` (4 subtypes) |
| `IssueKey` | `Issues` | — | — |
| `IssueLink` | `Responses` | — | — |
| `IssueLinkType` | `IssueLinkTypes` | — | — |
| `IssueLinkTypeRequest` | `Requests` | — | — |
| `IssueRequest` | `Requests` | — | — |
| `IssueResolvedActivityItem` | `Activities` | `SimpleValueActivityItem` | — |
| `IssueTag` | `Tags` | `Tag` | — |
| `IssueTimeTracker` | `Responses` | — | — |
| `IssueVoters` | `Issues` | — | — |
| `IssueWatcher` | `Issues` | — | — |
| `IssueWatchers` | `Issues` | — | — |
| `IssueWorkItem` | `Issues` | `BaseWorkItem` | — |
| `IssueWorkItemRequest` | `Requests` | `BaseWorkItemRequest` | — |
| `JenkinsChangesProcessor` | `Vcs` | `ChangesProcessor` | — |
| `JenkinsServer` | `Vcs` | `VcsServer` | — |
| `License` | `Admin` | — | — |
| `LicenseRequest` | `Requests` | — | — |
| `LimitedVisibility` | `Roles` | `Visibility` | — |
| `LinksActivityItem` | `Activities` | `MultiValueActivityItem` | — |
| `LocaleDescriptor` | `Settings` | — | — |
| `LocaleSettings` | `Settings` | — | — |
| `LocaleSettingsRequest` | `Requests` | — | — |
| `LocalizableBundleElement` | `Bundles` | `BundleElement` | `$type` (2 subtypes) |
| `LocalizableBundleElementRequest` | `Requests` | `BundleElementRequest` | `$type` (2 subtypes) |
| `Logo` | `Settings` | — | — |
| `Me` | `Responses` | `User` | — |
| `MultiBuildIssueCustomField` | `CustomFields` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiEnumIssueCustomField` | `CustomFields` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiGroupIssueCustomField` | `CustomFields` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiOwnedIssueCustomField` | `CustomFields` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiUserIssueCustomField` | `CustomFields` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiValueActivityItem` | `Activities` | `ActivityItem` | `$type` (9 subtypes) |
| `MultiVersionIssueCustomField` | `CustomFields` | `DatabaseMultiValueIssueCustomField` | — |
| `NestedGroup` | `Groups` | `UserGroup` | — |
| `NotificationSettings` | `Settings` | — | — |
| `NotificationSettingsRequest` | `Requests` | — | — |
| `NotificationsUserProfile` | `Users` | — | — |
| `NotificationsUserProfileRequest` | `Requests` | — | — |
| `OnlineUsers` | `Users` | — | — |
| `Organization` | `Admin` | — | — |
| `OrganizationRequest` | `Requests` | — | — |
| `OrganizationScope` | `Roles` | `AccessScope` | — |
| `OwnedBundle` | `Bundles` | `BaseBundle` | — |
| `OwnedBundleCustomFieldDefaults` | `CustomFields` | `BundleCustomFieldDefaults` | — |
| `OwnedBundleElement` | `Bundles` | `BundleElement` | — |
| `OwnedBundleElementRequest` | `Requests` | `BundleElementRequest` | — |
| `OwnedBundleRequest` | `Requests` | `BaseBundleRequest` | — |
| `OwnedProjectCustomField` | `CustomFields` | `BundleProjectCustomField` | — |
| `ParsedCommand` | `Commands` | — | — |
| `PeriodFieldFormat` | `CustomFields` | — | — |
| `PeriodIssueCustomField` | `CustomFields` | `IssueCustomField` | — |
| `PeriodProjectCustomField` | `CustomFields` | `ProjectCustomField` | — |
| `PeriodValue` | `CustomFields` | — | — |
| `Permission` | `Roles` | — | — |
| `PredefinedFilterField` | `CustomFields` | `FilterField` | — |
| `Project` | `Projects` | `IssueFolder` | — |
| `ProjectActivityItem` | `Activities` | `SingleValueActivityItem` | — |
| `ProjectBasedColorCoding` | `CustomFields` | `ColorCoding` | — |
| `ProjectColor` | `Projects` | — | — |
| `ProjectCustomField` | `CustomFields` | — | `$type` (11 subtypes) |
| `ProjectCustomFieldRequest` | `Requests` | — | — |
| `ProjectRequest` | `Requests` | `IssueFolderRequest` | — |
| `ProjectScope` | `Roles` | `AccessScope` | — |
| `ProjectTeam` | `Projects` | `UserGroup` | — |
| `ProjectTeamRequest` | `Requests` | `UserGroupRequest` | — |
| `ProjectTimeTrackingSettings` | `Projects` | — | — |
| `ProjectTimeTrackingSettingsRequest` | `Requests` | — | — |
| `PullRequest` | `Vcs` | — | — |
| `PullRequestChange` | `Vcs` | — | — |
| `PullRequestChangeActivityItem` | `Activities` | `CreatedDeletedActivityItem` | — |
| `PullRequestState` | `Vcs` | — | — |
| `Reaction` | `Issues` | — | — |
| `ReactionRequest` | `Requests` | — | — |
| `RegisteredUsersGroup` | `Groups` | `UserGroup` | — |
| `RestCorsSettings` | `Settings` | — | — |
| `RestCorsSettingsRequest` | `Requests` | — | — |
| `Role` | `Roles` | — | — |
| `RoleRequest` | `Requests` | — | — |
| `SavedQuery` | `SavedQueries` | `WatchFolder` | — |
| `SavedQueryRequest` | `Requests` | `WatchFolderRequest` | — |
| `SearchSuggestions` | `Search` | — | — |
| `SearchSuggestionsRequest` | `Requests` | — | — |
| `SimpleIssueCustomField` | `CustomFields` | `IssueCustomField` | `$type` (1 subtypes) |
| `SimpleProjectCustomField` | `CustomFields` | `ProjectCustomField` | `$type` (1 subtypes) |
| `SimpleValueActivityItem` | `Activities` | `SingleValueActivityItem` | `$type` (3 subtypes) |
| `SingleBuildIssueCustomField` | `CustomFields` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleEnumIssueCustomField` | `CustomFields` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleGroupIssueCustomField` | `CustomFields` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleOwnedIssueCustomField` | `CustomFields` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleUserIssueCustomField` | `CustomFields` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleValueActivityItem` | `Activities` | `ActivityItem` | `$type` (7 subtypes) |
| `SingleVersionIssueCustomField` | `CustomFields` | `DatabaseSingleValueIssueCustomField` | — |
| `SpaceChangesProcessor` | `Vcs` | `VcsHostingChangesProcessor` | — |
| `SpaceServer` | `Vcs` | `VcsHostingServer` | — |
| `Sprint` | `Agiles` | — | — |
| `SprintActivityItem` | `Activities` | `MultiValueActivityItem` | — |
| `SprintRequest` | `Requests` | — | — |
| `SprintsSettings` | `Agiles` | — | — |
| `StarWatchFolder` | `Issues` | `WatchFolder` | — |
| `StateBundle` | `Bundles` | `BaseBundle` | — |
| `StateBundleCustomFieldDefaults` | `CustomFields` | `BundleCustomFieldDefaults` | — |
| `StateBundleElement` | `Bundles` | `LocalizableBundleElement` | — |
| `StateBundleElementRequest` | `Requests` | `LocalizableBundleElementRequest` | — |
| `StateBundleRequest` | `Requests` | `BaseBundleRequest` | — |
| `StateIssueCustomField` | `CustomFields` | `DatabaseSingleValueIssueCustomField` | — |
| `StateMachineIssueCustomField` | `CustomFields` | `DatabaseSingleValueIssueCustomField` | — |
| `StateProjectCustomField` | `CustomFields` | `BundleProjectCustomField` | — |
| `StorageEntry` | `Admin` | — | — |
| `Suggestion` | `Commands` | — | — |
| `SwimlaneEntityAttributeValue` | `Agiles` | `DatabaseAttributeValue` | — |
| `SwimlaneSettings` | `Agiles` | — | `$type` (2 subtypes) |
| `SwimlaneValue` | `Agiles` | — | — |
| `SystemSettings` | `Settings` | — | — |
| `SystemSettingsRequest` | `Requests` | — | — |
| `Tag` | `Tags` | `WatchFolder` | `$type` (1 subtypes) |
| `TagRequest` | `Requests` | `WatchFolderRequest` | — |
| `TagSharingSettings` | `Tags` | — | — |
| `TagsActivityItem` | `Activities` | `MultiValueActivityItem` | — |
| `TeamcityChangesProcessor` | `Vcs` | `ChangesProcessor` | — |
| `TeamcityServer` | `Vcs` | `VcsServer` | — |
| `Telemetry` | `Responses` | — | — |
| `TextCustomFieldActivityItem` | `Activities` | `CustomFieldActivityItem` | — |
| `TextFieldValue` | `CustomFields` | — | — |
| `TextIssueCustomField` | `CustomFields` | `IssueCustomField` | — |
| `TextMarkupActivityItem` | `Activities` | `SimpleValueActivityItem` | — |
| `TextProjectCustomField` | `CustomFields` | `SimpleProjectCustomField` | — |
| `TimeTrackingUserProfile` | `Users` | — | — |
| `TimeTrackingUserProfileRequest` | `Requests` | — | — |
| `TimeZoneDescriptor` | `Settings` | — | — |
| `UnlimitedVisibility` | `Roles` | `Visibility` | — |
| `User` | `Users` | — | `$type` (2 subtypes) |
| `UserBundle` | `Bundles` | `Bundle` | — |
| `UserBundleRequest` | `Requests` | `BundleRequest` | — |
| `UserCustomFieldDefaults` | `CustomFields` | `CustomFieldDefaults` | — |
| `UserGroup` | `Groups` | — | `$type` (4 subtypes) |
| `UserGroupRequest` | `Requests` | — | `$type` (1 subtypes) |
| `UserProfiles` | `Users` | — | — |
| `UserProjectCustomField` | `CustomFields` | `BundleProjectCustomField` | — |
| `UserRequest` | `Requests` | — | — |
| `UserType` | `Users` | — | — |
| `UsesMarkupActivityItem` | `Activities` | `SimpleValueActivityItem` | — |
| `VcsChange` | `Vcs` | — | — |
| `VcsChangeActivityItem` | `Activities` | `CreatedDeletedActivityItem` | — |
| `VcsChangeRequest` | `Requests` | — | — |
| `VcsHostingChangesProcessor` | `Vcs` | `ChangesProcessor` | `$type` (7 subtypes) |
| `VcsHostingServer` | `Vcs` | `VcsServer` | `$type` (7 subtypes) |
| `VcsServer` | `Vcs` | — | `$type` (10 subtypes) |
| `VcsUnresolvedUser` | `Vcs` | `User` | — |
| `VersionBundle` | `Bundles` | `BaseBundle` | — |
| `VersionBundleCustomFieldDefaults` | `CustomFields` | `BundleCustomFieldDefaults` | — |
| `VersionBundleElement` | `Bundles` | `BundleElement` | — |
| `VersionBundleElementRequest` | `Requests` | `BundleElementRequest` | — |
| `VersionBundleRequest` | `Requests` | `BaseBundleRequest` | — |
| `VersionProjectCustomField` | `CustomFields` | `BundleProjectCustomField` | — |
| `Visibility` | `Roles` | — | `$type` (2 subtypes) |
| `VisibilityActivityItem` | `Activities` | `MultiValueActivityItem` | `$type` (2 subtypes) |
| `VisibilityGroupActivityItem` | `Activities` | `VisibilityActivityItem` | — |
| `VisibilityUserActivityItem` | `Activities` | `VisibilityActivityItem` | — |
| `VotersActivityItem` | `Activities` | `MultiValueActivityItem` | — |
| `WIPLimit` | `Agiles` | — | — |
| `WatchFolder` | `Issues` | `IssueFolder` | `$type` (4 subtypes) |
| `WatchFolderRequest` | `Requests` | `IssueFolderRequest` | `$type` (2 subtypes) |
| `WatchFolderSharingSettings` | `Issues` | — | — |
| `WorkItemActivityItem` | `Activities` | `CreatedDeletedActivityItem` | — |
| `WorkItemAttribute` | `WorkItems` | — | — |
| `WorkItemAttributePrototype` | `WorkItems` | — | — |
| `WorkItemAttributeValue` | `WorkItems` | — | — |
| `WorkItemAuthorActivityItem` | `Activities` | `SingleValueActivityItem` | — |
| `WorkItemDurationActivityItem` | `Activities` | `SingleValueActivityItem` | — |
| `WorkItemProjectAttribute` | `WorkItems` | — | — |
| `WorkItemType` | `WorkItems` | — | — |
| `WorkItemTypeActivityItem` | `Activities` | `MultiValueActivityItem` | — |
| `WorkItemTypeRequest` | `Requests` | — | — |
| `WorkTimeSettings` | `WorkItems` | — | — |
| `WorkTimeSettingsRequest` | `Requests` | — | — |

Polymorphic roots are dispatched at read time and written back with their discriminator — see [Polymorphism](Polymorphism) for the mechanism and its caveats.

## Parameter records

| Record | Members |
| --- | --- |
| `GetActivitiesPageParameters` | `Categories: string?`<br>`Reverse: bool?`<br>`Start: string?`<br>`End: string?`<br>`Author: string?`<br>`IssueQuery: string?`<br>`Cursor: string?`<br>`ActivityId: string?`<br>`Fields: string?` |
| `GetActivitiesParameters` | `Categories: string?`<br>`Reverse: bool?`<br>`Start: string?`<br>`End: string?`<br>`Author: string?`<br>`IssueQuery: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
| `GetAdminProjectsByIdIssuesParameters` | `CustomFields: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
| `GetAssignedRolesParameters` | `Query: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
| `GetGroupsParameters` | `Query: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
| `GetIssuesByIdActivitiesPageParameters` | `Categories: string?`<br>`Reverse: bool?`<br>`Start: string?`<br>`End: string?`<br>`Author: string?`<br>`Cursor: string?`<br>`ActivityId: string?`<br>`Fields: string?` |
| `GetIssuesByIdActivitiesParameters` | `Categories: string?`<br>`Reverse: bool?`<br>`Start: string?`<br>`End: string?`<br>`Author: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
| `GetIssuesParameters` | `Query: string?`<br>`CustomFields: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
| `GetTagsByIdIssuesParameters` | `CustomFields: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
| `GetTagsParameters` | `Query: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
| `GetWorkItemsParameters` | `Query: string?`<br>`StartDate: string?`<br>`EndDate: string?`<br>`Start: long?`<br>`End: long?`<br>`CreatedStart: long?`<br>`CreatedEnd: long?`<br>`UpdatedStart: long?`<br>`UpdatedEnd: long?`<br>`Author: string?`<br>`Creator: string?`<br>`Fields: string?`<br>`Skip: int?`<br>`Top: int?` |
