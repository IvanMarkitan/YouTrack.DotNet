namespace OpenApiDotNetCodeGen;

/// <summary>
/// The outcome of an operation whose failure is expected: a value, or the reason none was made.
/// A caller reads one through <see cref="Match{TResult}"/>, so the failure travels as data and
/// nothing is thrown to say that a document cannot be read.
/// </summary>
/// <typeparam name="TValue">The value a succeeded result carries.</typeparam>
/// <typeparam name="TError">The failure a failed result carries.</typeparam>
internal readonly struct Result<TValue, TError>
{
    private readonly TValue? _value;
    private readonly TError? _failure;

    private Result(TValue? value, TError? failure, bool succeeded)
    {
        _value = value;
        _failure = failure;
        Succeeded = succeeded;
    }

    /// <summary>True when the operation produced a value.</summary>
    public bool Succeeded { get; }

    /// <summary>True when the operation produced a failure instead.</summary>
    public bool Failed => !Succeeded;

    /// <summary>
    /// The value, for a caller that has already established <see cref="Succeeded"/>. Reading it
    /// from a failed result is a defect in the caller rather than an expected outcome, so it throws.
    /// </summary>
    public TValue Value => Succeeded
        ? _value!
        : throw new InvalidOperationException("a failed result carries no value.");

    /// <summary>
    /// The failure, for a caller that has already established <see cref="Failed"/>. Reading it
    /// from a succeeded result is a defect in the caller rather than an expected outcome, so it throws.
    /// </summary>
    public TError Failure => Failed
        ? _failure!
        : throw new InvalidOperationException("a succeeded result carries no failure.");

    /// <summary>A result holding <paramref name="value"/>.</summary>
    public static Result<TValue, TError> Ok(TValue value) => new(value, default, succeeded: true);

    /// <summary>A result holding <paramref name="failure"/>.</summary>
    public static Result<TValue, TError> Fail(TError failure) => new(default, failure, succeeded: false);

    /// <summary>The next result of a pipeline, which runs only when this one succeeded.</summary>
    public Result<TNext, TError> Map<TNext>(Func<TValue, TNext> map) => Succeeded
        ? Result<TNext, TError>.Ok(map(_value!))
        : Result<TNext, TError>.Fail(_failure!);

    /// <summary>The next step of a pipeline, which runs only when this one succeeded.</summary>
    public Result<TNext, TError> Bind<TNext>(Func<TValue, Result<TNext, TError>> bind) => Succeeded
        ? bind(_value!)
        : Result<TNext, TError>.Fail(_failure!);

    /// <summary>Reads the result as one value, having chosen what each outcome is worth.</summary>
    public TResult Match<TResult>(Func<TValue, TResult> succeeded, Func<TError, TResult> failed) =>
        Succeeded ? succeeded(_value!) : failed(_failure!);

    /// <summary>The same result with its failure rephrased, for a stage that wraps what it read.</summary>
    public Result<TValue, TNext> MapFailure<TNext>(Func<TError, TNext> map) => Succeeded
        ? Result<TValue, TNext>.Ok(_value!)
        : Result<TValue, TNext>.Fail(map(_failure!));
}