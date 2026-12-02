namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>Every runnable use case, in the order the guide presents them.</summary>
public static class ScenarioCatalog
{
    public static IReadOnlyList<ISampleScenario> All { get; } =
    [
        new SearchIssuesScenario(),
        new ReadIssueScenario(),
        new PageIssuesScenario(),
        new CreateIssueScenario(),
        new CommentOnIssueScenario(),
        new UploadAttachmentScenario(),
        new RunCommandScenario(),
        new LinkIssuesScenario(),
        new ReadCustomFieldsScenario(),
        new LogWorkScenario(),

        new RecentActivitiesScenario(),
        new ActivitiesPageScenario(),

        new AdminProjectsScenario(),
        new AdminCustomFieldsScenario(),
        new AdminTelemetryScenario(),

        new AgileBoardsScenario(),
        new AgileSprintsScenario(),

        new ListArticlesScenario(),
        new ReadArticleScenario(),
        new ArticleCommentsScenario(),

        new AssignedRolesScenario(),
        new CommandAssistScenario(),

        new ListGroupsScenario(),
        new GroupMembersScenario(),

        new IssueLinkTypesScenario(),
        new IssueCountScenario(),
        new PermissionsScenario(),
        new RolesScenario(),

        new ListSavedQueriesScenario(),
        new CreateSavedQueryScenario(),

        new SearchAssistScenario(),

        new ListTagsScenario(),
        new AttachTagScenario(),

        new MeScenario(),
        new ListUsersScenario(),
        new UserSavedQueriesScenario(),

        new WorkItemReportScenario(),
    ];
}