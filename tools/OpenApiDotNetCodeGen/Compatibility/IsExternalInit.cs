#if NETSTANDARD2_0
namespace System.Runtime.CompilerServices;

/// <summary>
/// The marker an <c>init</c> accessor compiles against. The compiler asks for it by name and
/// netstandard2.0 predates it, so the analyzer-facing build declares it here.
/// </summary>
internal static class IsExternalInit
{
}
#endif