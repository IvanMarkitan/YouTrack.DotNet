#if NETSTANDARD2_0
namespace System.Diagnostics.CodeAnalysis;

/// <summary>
/// The marker on a constructor that sets every <c>required</c> member itself. netstandard2.0
/// predates it, so the analyzer-facing build declares it here.
/// </summary>
[AttributeUsage(AttributeTargets.Constructor, Inherited = false)]
internal sealed class SetsRequiredMembersAttribute : Attribute
{
}
#endif