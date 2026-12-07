#if NETSTANDARD2_0
namespace System.Diagnostics;

/// <summary>
/// The exception thrown for a path the code believes cannot be reached. netstandard2.0 predates
/// it, so the analyzer-facing build declares it here.
/// </summary>
internal sealed class UnreachableException : Exception
{
    public UnreachableException()
        : base("The program executed an instruction that was thought to be unreachable.")
    {
    }

    public UnreachableException(string? message)
        : base(message)
    {
    }
}
#endif