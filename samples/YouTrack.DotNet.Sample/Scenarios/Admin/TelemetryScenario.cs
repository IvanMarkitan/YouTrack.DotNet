namespace YouTrack.DotNet.Sample.Scenarios.Admin;

public sealed class TelemetryScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read the installation telemetry summary.";

    public override async Task RunAsync(SampleContext context)
    {
        var telemetry = (await context.Api.GetAdminTelemetryAsync(
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  telemetry received ({telemetry.GetType().Name})");
    }
}