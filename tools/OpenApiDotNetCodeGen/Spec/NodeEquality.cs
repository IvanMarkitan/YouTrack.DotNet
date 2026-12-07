using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// What value equality means for one node of the intermediate representation: a schema is the value
/// its element carries, a collection is its members in order, and a map is its entries whatever the
/// order. A record's own equality compares a list by reference and a <see cref="JsonElement"/> by the
/// document it came from, so two loads of one document would never compare equal; every node states
/// its members through these helpers instead.
/// </summary>
internal static class NodeEquality
{
    /// <summary>
    /// Two schemas are the same value when they hold the same JSON. The elements can come from
    /// separate documents, so the comparison is structural rather than by reference. An undefined
    /// element — a body or parameter the document never wrote — carries no instance to compare.
    /// </summary>
    public static bool SameSchema(JsonElement left, JsonElement right) =>
        left.ValueKind == right.ValueKind &&
        (left.ValueKind == JsonValueKind.Undefined || JsonElement.DeepEquals(left, right));

    public static bool SameSequence<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (!EqualityComparer<T>.Default.Equals(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    public static bool SameMap<T>(
        IReadOnlyDictionary<string, T> left,
        IReadOnlyDictionary<string, T> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        foreach (var entry in left)
        {
            if (!right.TryGetValue(entry.Key, out var value) ||
                !EqualityComparer<T>.Default.Equals(entry.Value, value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A collection whose order carries nothing, such as the names a schema requires.</summary>
    public static bool SameSet(IReadOnlyCollection<string> left, IReadOnlyCollection<string> right) =>
        ReferenceEquals(left, right) ||
        (left.Count == right.Count && new HashSet<string>(left, StringComparer.Ordinal).SetEquals(right));

    public static int HashSchema(JsonElement value) =>
        value.ValueKind == JsonValueKind.Undefined ? 0 : value.GetRawText().GetHashCode();

    public static int HashSequence<T>(IReadOnlyList<T> values)
    {
        var hash = 17;
        foreach (var value in values)
        {
            hash = Combine(hash, EqualityComparer<T>.Default.GetHashCode(value!));
        }

        return hash;
    }

    public static int HashMap<T>(IReadOnlyDictionary<string, T> values)
    {
        var hash = 17;
        foreach (var entry in values.OrderBy(static entry => entry.Key, StringComparer.Ordinal))
        {
            hash = Combine(hash, entry.Key.GetHashCode());
            hash = Combine(hash, EqualityComparer<T>.Default.GetHashCode(entry.Value!));
        }

        return hash;
    }

    public static int Combine(int seed, int value) => unchecked((seed * 31) + value);
}