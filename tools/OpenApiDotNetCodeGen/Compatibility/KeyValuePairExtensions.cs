#if NETSTANDARD2_0
namespace System.Collections.Generic;

/// <summary>
/// The pair deconstruction the NET runtimes give a <see cref="KeyValuePair{TKey,TValue}"/>.
/// netstandard2.0 predates it, so the analyzer-facing build declares it here.
/// </summary>
internal static class KeyValuePairExtensions
{
    public static void Deconstruct<TKey, TValue>(
        this KeyValuePair<TKey, TValue> pair,
        out TKey key,
        out TValue value)
    {
        key = pair.Key;
        value = pair.Value;
    }
}
#endif