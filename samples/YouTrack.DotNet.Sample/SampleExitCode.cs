namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>The codes the sample returns when it stops before or after running scenarios.</summary>
public static class SampleExitCode
{
    /// <summary>Nothing failed: help, the catalog, or a run where every scenario succeeded.</summary>
    public const int Success = 0;

    /// <summary>At least one scenario failed.</summary>
    public const int Failed = 1;

    /// <summary>The command line or the environment cannot be acted on.</summary>
    public const int Usage = 2;
}