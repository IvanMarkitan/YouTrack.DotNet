namespace YouTrack.DotNet.Sample.Scenarios.Admin;

internal static class ScenarioGroup
{
    public const string Name = "Admin";
    public const string Prefix = "admin";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ProjectsScenario(),
        new CustomFieldsScenario(),
        new TelemetryScenario(),
    ];
}