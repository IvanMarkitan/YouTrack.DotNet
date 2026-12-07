namespace OpenApiDotNetCodeGen;

/// <summary>
/// A value that may be absent, keeping "not given" apart from "given but empty". An absent value
/// cannot be read on its own: <see cref="OrElse"/> and <see cref="Match{TResult}"/> each name what
/// the absence is worth, so no consumer falls back to a null or a placeholder by accident.
/// </summary>
/// <typeparam name="T">The value a present option carries.</typeparam>
public readonly struct Option<T>
{
    private readonly T? _value;

    private Option(T value)
    {
        _value = value;
        IsSome = true;
    }

    /// <summary>True when a value is present, whether or not it is empty.</summary>
    public bool IsSome { get; }

    /// <summary>True when no value was given.</summary>
    public bool IsNone => !IsSome;

    /// <summary>The option that carries nothing.</summary>
    public static Option<T> None => default;

    /// <summary>
    /// The option that carries <paramref name="value"/>. A null is a defect in the caller rather
    /// than an absent value, so it throws instead of quietly becoming <see cref="None"/>.
    /// </summary>
    public static Option<T> Some(T value)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        return new Option<T>(value);
    }

    /// <summary>
    /// Reads a nullable value as an option: null is <see cref="None"/>, and anything else — an empty
    /// string included — is present.
    /// </summary>
    public static Option<T> From(T? value) => value is null ? None : new Option<T>(value);

    /// <summary>The value, or <paramref name="fallback"/> when none was given.</summary>
    public T OrElse(T fallback) => IsSome ? _value! : fallback;

    /// <summary>Reads the option as one value, having chosen what absence is worth.</summary>
    public TResult Match<TResult>(Func<T, TResult> some, Func<TResult> none) =>
        IsSome ? some(_value!) : none();

    /// <summary>Turns the value into another, carrying absence through.</summary>
    public Option<TNext> Map<TNext>(Func<T, TNext> map) =>
        IsSome ? Option<TNext>.Some(map(_value!)) : Option<TNext>.None;
}