#if NETSTANDARD2_0
namespace System.Collections.Generic;

/// <summary>
/// The dictionary and sequence helpers the NET runtimes carry and netstandard2.0 does not.
/// </summary>
internal static class CollectionCompatibility
{
    public static TValue? GetValueOrDefault<TKey, TValue>(
        this IReadOnlyDictionary<TKey, TValue> dictionary,
        TKey key) =>
        dictionary.TryGetValue(key, out var value) ? value : default;

    public static TValue GetValueOrDefault<TKey, TValue>(
        this IReadOnlyDictionary<TKey, TValue> dictionary,
        TKey key,
        TValue defaultValue) =>
        dictionary.TryGetValue(key, out var value) ? value : defaultValue;

    public static HashSet<T> ToHashSet<T>(this IEnumerable<T> values) =>
        new(values);

    public static HashSet<T> ToHashSet<T>(this IEnumerable<T> values, IEqualityComparer<T> comparer) =>
        new(values, comparer);

    public static IOrderedEnumerable<T> Order<T>(this IEnumerable<T> values) =>
        values.OrderBy(value => value);

    public static IOrderedEnumerable<T> Order<T>(this IEnumerable<T> values, IComparer<T>? comparer) =>
        values.OrderBy(value => value, comparer);

    public static IOrderedEnumerable<T> OrderDescending<T>(this IEnumerable<T> values) =>
        values.OrderByDescending(value => value);

    public static IEnumerable<T> DistinctBy<T, TKey>(
        this IEnumerable<T> values,
        Func<T, TKey> key) =>
        values.GroupBy(key).Select(group => group.First());

    public static IEnumerable<T> DistinctBy<T, TKey>(
        this IEnumerable<T> values,
        Func<T, TKey> key,
        IEqualityComparer<TKey> comparer) =>
        values.GroupBy(key, comparer).Select(group => group.First());
}
#endif