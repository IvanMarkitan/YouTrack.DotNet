namespace YouTrack.DotNet.Generator;

/// <summary>
/// Maps a schema to the model folder it belongs to. The rules are ordered: the first match wins,
/// so broader patterns sit before the domains they could otherwise shadow (for example,
/// <c>IssueTag</c> before <c>Issue*</c> and <c>ProjectScope</c> before <c>Project*</c>).
/// </summary>
internal static class ModelDomains
{
    /// <summary>The folder for a model no rule recognizes, so a new spec still generates.</summary>
    public const string Fallback = "Shared";

    public static string Resolve(string name)
    {
        if (Suffix(name, "ActivityItem") || Prefix(name, "Activity") || name is "Event")
        {
            return "Activities";
        }

        if (Prefix(name, "Agile") || Prefix(name, "Sprint") || Contains(name, "Swimlane") ||
            name is "WIPLimit" or "ColumnSettings")
        {
            return "Agiles";
        }

        if (Contains(name, "CustomField") || Contains(name, "FieldDefaults") || Contains(name, "ColorCoding") ||
            name is "DatabaseAttributeValue" or "PeriodValue" or "TextFieldValue" or "PeriodFieldFormat" or
                "FieldStyle" or "FieldType" or "FilterField" or "CustomFilterField" or "PredefinedFilterField" or
                "FieldBasedCondition")
        {
            return "CustomFields";
        }

        if (Contains(name, "Bundle"))
        {
            return "Bundles";
        }

        if (name is "IssueLinkType")
        {
            return "IssueLinkTypes";
        }

        if (Prefix(name, "Tag") || name is "IssueTag")
        {
            return "Tags";
        }

        if (name is "UserGroup" or "AllUsersGroup" or "RegisteredUsersGroup" or "NestedGroup")
        {
            return "Groups";
        }

        if (Prefix(name, "User") || name is "Me" or "OnlineUsers" || Contains(name, "UserProfile"))
        {
            return "Users";
        }

        if (Prefix(name, "Vcs") || Prefix(name, "BitBucket") || Prefix(name, "Bitbucket") ||
            Prefix(name, "Gitea") || Prefix(name, "GitHub") || Prefix(name, "GitLab") ||
            Prefix(name, "Gogs") || Prefix(name, "Jenkins") || Prefix(name, "Space") ||
            Prefix(name, "Teamcity") || Prefix(name, "PullRequest") ||
            name is "ChangesProcessor" or "ExternalIssue" ||
            Suffix(name, "Server") || Suffix(name, "ChangesProcessor"))
        {
            return "Vcs";
        }

        if (Prefix(name, "Article") || name is "BaseArticle" or "ExternalArticle")
        {
            return "Articles";
        }

        if (Prefix(name, "Command") || name is "ParsedCommand" or "Suggestion")
        {
            return "Commands";
        }

        if (name is "SavedQuery")
        {
            return "SavedQueries";
        }

        if (Prefix(name, "Search"))
        {
            return "Search";
        }

        if (name is "AccessScope" or "GlobalScope" or "OrganizationScope" or "ProjectScope" or
                "LimitedVisibility" or "UnlimitedVisibility" or "Visibility" or
                "Permission" or "Role" or "AssignedRole" ||
            Suffix(name, "Scope") || Suffix(name, "Visibility"))
        {
            return "Roles";
        }

        if (Prefix(name, "Project"))
        {
            return "Projects";
        }

        if (Prefix(name, "Issue") ||
            name is "DuplicateVote" or "Reaction" or "StarWatchFolder" or "WatchFolder" or
                "WatchFolderSharingSettings")
        {
            return "Issues";
        }

        if (Prefix(name, "WorkItem") || name is "BaseWorkItem" or "WorkTimeSettings" or "DurationValue")
        {
            return "WorkItems";
        }

        if (Prefix(name, "Backup") ||
            name is "DatabaseBackupSettings" or "License" or "Telemetry" or "Organization" or "StorageEntry")
        {
            return "Admin";
        }

        if (Suffix(name, "Settings") || Suffix(name, "Descriptor") || name is "Logo")
        {
            return "Settings";
        }

        return Fallback;
    }

    private static bool Prefix(string name, string value) =>
        name.StartsWith(value, StringComparison.Ordinal);

    private static bool Suffix(string name, string value) =>
        name.EndsWith(value, StringComparison.Ordinal);

    private static bool Contains(string name, string value) =>
        name.Contains(value, StringComparison.Ordinal);
}