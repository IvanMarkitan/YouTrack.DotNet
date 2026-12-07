#if NETSTANDARD2_0
namespace System;

/// <summary>
/// The offset a range expression starts or ends at. netstandard2.0 predates it, so the
/// analyzer-facing build declares it here; the compiler names the type and its constructor.
/// </summary>
internal readonly struct Index : IEquatable<Index>
{
    private readonly int _value;

    public Index(int value, bool fromEnd = false) =>
        _value = fromEnd ? ~value : value;

    public int Value => _value < 0 ? ~_value : _value;

    public bool IsFromEnd => _value < 0;

    public static Index Start => new(0);

    public static Index End => new(0, fromEnd: true);

    public static Index FromStart(int value) => new(value);

    public static Index FromEnd(int value) => new(value, fromEnd: true);

    public static implicit operator Index(int value) => new(value);

    public int GetOffset(int length)
    {
        var offset = IsFromEnd ? length - Value : Value;
        if ((uint)offset > (uint)length)
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }

        return offset;
    }

    public bool Equals(Index other) => _value == other._value;

    public override bool Equals(object? value) => value is Index other && Equals(other);

    public override int GetHashCode() => _value;

    public static bool operator ==(Index left, Index right) => left.Equals(right);

    public static bool operator !=(Index left, Index right) => !left.Equals(right);

    public override string ToString() => IsFromEnd ? $"^{Value}" : Value.ToString();
}

/// <summary>The pair of offsets a range expression names, and the length it spans.</summary>
internal readonly struct Range : IEquatable<Range>
{
    public Range(Index start, Index end)
    {
        Start = start;
        End = end;
    }

    public Index Start { get; }

    public Index End { get; }

    public static Range All => new(Index.Start, Index.End);

    public static Range StartAt(Index start) => new(start, Index.End);

    public static Range EndAt(Index end) => new(Index.Start, end);

    public (int Offset, int Length) GetOffsetAndLength(int length)
    {
        var start = Start.GetOffset(length);
        var end = End.GetOffset(length);
        if ((uint)end > (uint)length || (uint)start > (uint)end)
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }

        return (start, end - start);
    }

    public bool Equals(Range other) => Start.Equals(other.Start) && End.Equals(other.End);

    public override bool Equals(object? value) => value is Range other && Equals(other);

    public override int GetHashCode() => (Start.GetHashCode() * 397) ^ End.GetHashCode();

    public static bool operator ==(Range left, Range right) => left.Equals(right);

    public static bool operator !=(Range left, Range right) => !left.Equals(right);

    public override string ToString() => $"{Start}..{End}";
}
#endif