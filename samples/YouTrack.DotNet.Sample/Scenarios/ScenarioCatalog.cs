namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>
/// Every runnable use case, in the order the guide presents them. Each folder under
/// <c>Scenarios/</c> contributes its own ordered list.
/// </summary>
public static class ScenarioCatalog
{
    public static IReadOnlyList<ISampleScenario> All { get; } =
    [
        .. Issues.ScenarioGroup.Scenarios,
        .. Activities.ScenarioGroup.Scenarios,
        .. ActivitiesPage.ScenarioGroup.Scenarios,
        .. Admin.ScenarioGroup.Scenarios,
        .. AgileBoards.ScenarioGroup.Scenarios,
        .. Articles.ScenarioGroup.Scenarios,
        .. AssignedRoles.ScenarioGroup.Scenarios,
        .. Commands.ScenarioGroup.Scenarios,
        .. Groups.ScenarioGroup.Scenarios,
        .. IssueLinkTypes.ScenarioGroup.Scenarios,
        .. IssuesGetter.ScenarioGroup.Scenarios,
        .. Permissions.ScenarioGroup.Scenarios,
        .. Roles.ScenarioGroup.Scenarios,
        .. SavedQueries.ScenarioGroup.Scenarios,
        .. Search.ScenarioGroup.Scenarios,
        .. Tags.ScenarioGroup.Scenarios,
        .. Users.ScenarioGroup.Scenarios,
        .. WorkItems.ScenarioGroup.Scenarios,
    ];
}