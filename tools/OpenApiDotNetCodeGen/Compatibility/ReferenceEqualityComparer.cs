#if NETSTANDARD2_0
using System.Runtime.CompilerServices;

namespace System.Collections.Generic;

/// <summary>
/// The comparer that tells two references apart by identity alone. netstandard2.0 predates it, so
/// the analyzer-facing build declares it here; <see cref="IEqualityComparer{T}"/> is contravariant,
/// so one over <see cref="object"/> also serves a dictionary of anything else.
/// </summary>
internal sealed class ReferenceEqualityComparer : IEqualityComparer<object>
{
    private ReferenceEqualityComparer()
    {
    }

    public static ReferenceEqualityComparer Instance { get; } = new();

    bool IEqualityComparer<object>.Equals(object? left, object? right) => ReferenceEquals(left, right);

    int IEqualityComparer<object>.GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
}
#endif