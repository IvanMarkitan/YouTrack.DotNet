namespace YouTrack.DotNet.Sample.Scenarios.Users;

public sealed class MeScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read the account that owns the token.";

    public override async Task RunAsync(SampleContext context)
    {
        var me = (await context.Api.GetUsersMeAsync(
            fields: "id,login,fullName,email",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {me.Login} ({me.FullName}, {me.Email})");
    }
}