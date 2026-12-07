namespace System.Runtime.CompilerServices;

/// <summary>
/// Lets a <c>record</c> declare an <c>init</c> member on netstandard2.0, whose reference assemblies
/// predate the marker. The core carries the same file beside its second target.
/// </summary>
internal static class IsExternalInit
{
}