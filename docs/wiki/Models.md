# Models

All **232** schemas of the OpenAPI document are emitted as `public partial class` declarations in the `YouTrack.DotNet.Contracts` namespace, one file per type (`src/YouTrack.DotNet.Contracts/Models/<Name>.g.cs`). Properties are `get; set;` and carry `[JsonPropertyName]`, so wire names such as `idReadable` or `$type` do not depend on a naming policy.

Three spec features shape the output:

* `allOf` with a single `$ref` becomes C# inheritance — the child class declares only its own properties, so inherited members are set through the base type.
* A schema with a discriminator and descendants is marked [`[YouTrackDiscriminator]`](Polymorphism) and its *own* `$type` property is dropped, because the converter writes the discriminator.
* `readOnly` and `enum` annotations are documented in `<remarks>`; they are not enforced at runtime, so a read-only property is still settable and simply ignored by the server.

`JsonElement?` appears where the spec leaves a property untyped, for example `ActivityItem.added`. `List<T>?` appears for arrays. A required reference property is non-nullable and initialized with `default!`; everything else is nullable.

| Model | Base class | Discriminator |
| --- | --- | --- |
| `AccessScope` | — | `$type` (3 subtypes) |
| `ActivityCategory` | — | — |
| `ActivityCursorPage` | — | — |
| `ActivityItem` | — | `$type` (27 subtypes) |
| `Agile` | — | — |
| `AgileColumn` | — | — |
| `AgileColumnFieldValue` | `DatabaseAttributeValue` | — |
| `AgileSharingSettings` | — | — |
| `AgileStatus` | — | — |
| `AllUsersGroup` | `UserGroup` | — |
| `AppearanceSettings` | — | — |
| `Article` | `BaseArticle` | — |
| `ArticleAttachment` | — | — |
| `ArticleComment` | — | — |
| `AssignedRole` | — | — |
| `AttachmentActivityItem` | `CreatedDeletedActivityItem` | — |
| `AttributeBasedSwimlaneSettings` | `SwimlaneSettings` | — |
| `BackupError` | — | — |
| `BackupFile` | — | — |
| `BackupStatus` | — | — |
| `BaseArticle` | — | `$type` (1 subtypes) |
| `BaseBundle` | `Bundle` | `$type` (5 subtypes) |
| `BaseWorkItem` | — | `$type` (1 subtypes) |
| `BitBucketChangesProcessor` | `VcsHostingChangesProcessor` | — |
| `BitBucketServer` | `VcsHostingServer` | — |
| `BitbucketStandaloneChangesProcessor` | `VcsHostingChangesProcessor` | — |
| `BitbucketStandaloneServer` | `VcsHostingServer` | — |
| `BuildBundle` | `BaseBundle` | — |
| `BuildBundleCustomFieldDefaults` | `BundleCustomFieldDefaults` | — |
| `BuildBundleElement` | `BundleElement` | — |
| `BuildProjectCustomField` | `BundleProjectCustomField` | — |
| `Bundle` | — | `$type` (7 subtypes) |
| `BundleCustomFieldDefaults` | `CustomFieldDefaults` | `$type` (5 subtypes) |
| `BundleElement` | — | `$type` (6 subtypes) |
| `BundleProjectCustomField` | `ProjectCustomField` | `$type` (6 subtypes) |
| `ChangesProcessor` | — | `$type` (10 subtypes) |
| `ColorCoding` | — | `$type` (2 subtypes) |
| `ColumnSettings` | — | — |
| `CommandLimitedVisibility` | `CommandVisibility` | — |
| `CommandList` | — | — |
| `CommandUnlimitedVisibility` | `CommandVisibility` | — |
| `CommandVisibility` | — | `$type` (2 subtypes) |
| `CommentActivityItem` | `CreatedDeletedActivityItem` | — |
| `CommentAttachmentsActivityItem` | `MultiValueActivityItem` | — |
| `CreatedDeletedActivityItem` | `ActivityItem` | `$type` (6 subtypes) |
| `CustomField` | — | — |
| `CustomFieldActivityItem` | `ActivityItem` | `$type` (1 subtypes) |
| `CustomFieldCondition` | — | `$type` (1 subtypes) |
| `CustomFieldDefaults` | — | `$type` (7 subtypes) |
| `CustomFilterField` | `FilterField` | — |
| `DatabaseAttributeValue` | — | `$type` (2 subtypes) |
| `DatabaseBackupSettings` | — | — |
| `DatabaseMultiValueIssueCustomField` | `IssueCustomField` | `$type` (6 subtypes) |
| `DatabaseSingleValueIssueCustomField` | `IssueCustomField` | `$type` (8 subtypes) |
| `DateFormatDescriptor` | — | — |
| `DateIssueCustomField` | `SimpleIssueCustomField` | — |
| `DuplicateVote` | — | — |
| `DurationValue` | — | — |
| `EmailSettings` | — | — |
| `EnumBundle` | `BaseBundle` | — |
| `EnumBundleCustomFieldDefaults` | `BundleCustomFieldDefaults` | — |
| `EnumBundleElement` | `LocalizableBundleElement` | — |
| `EnumProjectCustomField` | `BundleProjectCustomField` | — |
| `Event` | — | — |
| `ExternalArticle` | — | — |
| `ExternalIssue` | — | — |
| `FieldBasedColorCoding` | `ColorCoding` | — |
| `FieldBasedCondition` | `CustomFieldCondition` | — |
| `FieldStyle` | — | — |
| `FieldType` | — | — |
| `FilterField` | — | `$type` (2 subtypes) |
| `GeneralUserProfile` | — | — |
| `GitHubChangesProcessor` | `VcsHostingChangesProcessor` | — |
| `GitHubServer` | `VcsHostingServer` | — |
| `GitLabChangesProcessor` | `VcsHostingChangesProcessor` | — |
| `GitLabServer` | `VcsHostingServer` | — |
| `GiteaChangesProcessor` | `VcsHostingChangesProcessor` | — |
| `GiteaServer` | `VcsHostingServer` | — |
| `GlobalScope` | `AccessScope` | — |
| `GlobalSettings` | — | — |
| `GlobalTimeTrackingSettings` | — | — |
| `GogsChangesProcessor` | `VcsHostingChangesProcessor` | — |
| `GogsServer` | `VcsHostingServer` | — |
| `GroupProjectCustomField` | `ProjectCustomField` | — |
| `Issue` | — | — |
| `IssueAttachment` | — | — |
| `IssueBasedSwimlaneSettings` | `SwimlaneSettings` | — |
| `IssueComment` | — | — |
| `IssueCountResponse` | — | — |
| `IssueCreatedActivityItem` | `CreatedDeletedActivityItem` | — |
| `IssueCustomField` | — | `$type` (20 subtypes) |
| `IssueFolder` | — | `$type` (6 subtypes) |
| `IssueKey` | — | — |
| `IssueLink` | — | — |
| `IssueLinkType` | — | — |
| `IssueResolvedActivityItem` | `SimpleValueActivityItem` | — |
| `IssueTag` | `Tag` | — |
| `IssueTimeTracker` | — | — |
| `IssueVoters` | — | — |
| `IssueWatcher` | — | — |
| `IssueWatchers` | — | — |
| `IssueWorkItem` | `BaseWorkItem` | — |
| `JenkinsChangesProcessor` | `ChangesProcessor` | — |
| `JenkinsServer` | `VcsServer` | — |
| `License` | — | — |
| `LimitedVisibility` | `Visibility` | — |
| `LinksActivityItem` | `MultiValueActivityItem` | — |
| `LocaleDescriptor` | — | — |
| `LocaleSettings` | — | — |
| `LocalizableBundleElement` | `BundleElement` | `$type` (2 subtypes) |
| `Logo` | — | — |
| `Me` | `User` | — |
| `MultiBuildIssueCustomField` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiEnumIssueCustomField` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiGroupIssueCustomField` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiOwnedIssueCustomField` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiUserIssueCustomField` | `DatabaseMultiValueIssueCustomField` | — |
| `MultiValueActivityItem` | `ActivityItem` | `$type` (9 subtypes) |
| `MultiVersionIssueCustomField` | `DatabaseMultiValueIssueCustomField` | — |
| `NestedGroup` | `UserGroup` | — |
| `NotificationSettings` | — | — |
| `NotificationsUserProfile` | — | — |
| `OnlineUsers` | — | — |
| `Organization` | — | — |
| `OrganizationScope` | `AccessScope` | — |
| `OwnedBundle` | `BaseBundle` | — |
| `OwnedBundleCustomFieldDefaults` | `BundleCustomFieldDefaults` | — |
| `OwnedBundleElement` | `BundleElement` | — |
| `OwnedProjectCustomField` | `BundleProjectCustomField` | — |
| `ParsedCommand` | — | — |
| `PeriodFieldFormat` | — | — |
| `PeriodIssueCustomField` | `IssueCustomField` | — |
| `PeriodProjectCustomField` | `ProjectCustomField` | — |
| `PeriodValue` | — | — |
| `Permission` | — | — |
| `PredefinedFilterField` | `FilterField` | — |
| `Project` | `IssueFolder` | — |
| `ProjectActivityItem` | `SingleValueActivityItem` | — |
| `ProjectBasedColorCoding` | `ColorCoding` | — |
| `ProjectColor` | — | — |
| `ProjectCustomField` | — | `$type` (11 subtypes) |
| `ProjectScope` | `AccessScope` | — |
| `ProjectTeam` | `UserGroup` | — |
| `ProjectTimeTrackingSettings` | — | — |
| `PullRequest` | — | — |
| `PullRequestChange` | — | — |
| `PullRequestChangeActivityItem` | `CreatedDeletedActivityItem` | — |
| `PullRequestState` | — | — |
| `Reaction` | — | — |
| `RegisteredUsersGroup` | `UserGroup` | — |
| `RestCorsSettings` | — | — |
| `Role` | — | — |
| `SavedQuery` | `WatchFolder` | — |
| `SearchSuggestions` | — | — |
| `SimpleIssueCustomField` | `IssueCustomField` | `$type` (1 subtypes) |
| `SimpleProjectCustomField` | `ProjectCustomField` | `$type` (1 subtypes) |
| `SimpleValueActivityItem` | `SingleValueActivityItem` | `$type` (3 subtypes) |
| `SingleBuildIssueCustomField` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleEnumIssueCustomField` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleGroupIssueCustomField` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleOwnedIssueCustomField` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleUserIssueCustomField` | `DatabaseSingleValueIssueCustomField` | — |
| `SingleValueActivityItem` | `ActivityItem` | `$type` (7 subtypes) |
| `SingleVersionIssueCustomField` | `DatabaseSingleValueIssueCustomField` | — |
| `SpaceChangesProcessor` | `VcsHostingChangesProcessor` | — |
| `SpaceServer` | `VcsHostingServer` | — |
| `Sprint` | — | — |
| `SprintActivityItem` | `MultiValueActivityItem` | — |
| `SprintsSettings` | — | — |
| `StarWatchFolder` | `WatchFolder` | — |
| `StateBundle` | `BaseBundle` | — |
| `StateBundleCustomFieldDefaults` | `BundleCustomFieldDefaults` | — |
| `StateBundleElement` | `LocalizableBundleElement` | — |
| `StateIssueCustomField` | `DatabaseSingleValueIssueCustomField` | — |
| `StateMachineIssueCustomField` | `DatabaseSingleValueIssueCustomField` | — |
| `StateProjectCustomField` | `BundleProjectCustomField` | — |
| `StorageEntry` | — | — |
| `Suggestion` | — | — |
| `SwimlaneEntityAttributeValue` | `DatabaseAttributeValue` | — |
| `SwimlaneSettings` | — | `$type` (2 subtypes) |
| `SwimlaneValue` | — | — |
| `SystemSettings` | — | — |
| `Tag` | `WatchFolder` | `$type` (1 subtypes) |
| `TagSharingSettings` | — | — |
| `TagsActivityItem` | `MultiValueActivityItem` | — |
| `TeamcityChangesProcessor` | `ChangesProcessor` | — |
| `TeamcityServer` | `VcsServer` | — |
| `Telemetry` | — | — |
| `TextCustomFieldActivityItem` | `CustomFieldActivityItem` | — |
| `TextFieldValue` | — | — |
| `TextIssueCustomField` | `IssueCustomField` | — |
| `TextMarkupActivityItem` | `SimpleValueActivityItem` | — |
| `TextProjectCustomField` | `SimpleProjectCustomField` | — |
| `TimeTrackingUserProfile` | — | — |
| `TimeZoneDescriptor` | — | — |
| `UnlimitedVisibility` | `Visibility` | — |
| `User` | — | `$type` (2 subtypes) |
| `UserBundle` | `Bundle` | — |
| `UserCustomFieldDefaults` | `CustomFieldDefaults` | — |
| `UserGroup` | — | `$type` (4 subtypes) |
| `UserProfiles` | — | — |
| `UserProjectCustomField` | `BundleProjectCustomField` | — |
| `UserType` | — | — |
| `UsesMarkupActivityItem` | `SimpleValueActivityItem` | — |
| `VcsChange` | — | — |
| `VcsChangeActivityItem` | `CreatedDeletedActivityItem` | — |
| `VcsHostingChangesProcessor` | `ChangesProcessor` | `$type` (7 subtypes) |
| `VcsHostingServer` | `VcsServer` | `$type` (7 subtypes) |
| `VcsServer` | — | `$type` (10 subtypes) |
| `VcsUnresolvedUser` | `User` | — |
| `VersionBundle` | `BaseBundle` | — |
| `VersionBundleCustomFieldDefaults` | `BundleCustomFieldDefaults` | — |
| `VersionBundleElement` | `BundleElement` | — |
| `VersionProjectCustomField` | `BundleProjectCustomField` | — |
| `Visibility` | — | `$type` (2 subtypes) |
| `VisibilityActivityItem` | `MultiValueActivityItem` | `$type` (2 subtypes) |
| `VisibilityGroupActivityItem` | `VisibilityActivityItem` | — |
| `VisibilityUserActivityItem` | `VisibilityActivityItem` | — |
| `VotersActivityItem` | `MultiValueActivityItem` | — |
| `WIPLimit` | — | — |
| `WatchFolder` | `IssueFolder` | `$type` (4 subtypes) |
| `WatchFolderSharingSettings` | — | — |
| `WorkItemActivityItem` | `CreatedDeletedActivityItem` | — |
| `WorkItemAttribute` | — | — |
| `WorkItemAttributePrototype` | — | — |
| `WorkItemAttributeValue` | — | — |
| `WorkItemAuthorActivityItem` | `SingleValueActivityItem` | — |
| `WorkItemDurationActivityItem` | `SingleValueActivityItem` | — |
| `WorkItemProjectAttribute` | — | — |
| `WorkItemType` | — | — |
| `WorkItemTypeActivityItem` | `MultiValueActivityItem` | — |
| `WorkTimeSettings` | — | — |

Polymorphic roots are dispatched at read time and written back with their discriminator — see [Polymorphism](Polymorphism) for the mechanism and its caveats.
