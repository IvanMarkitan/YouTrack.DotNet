namespace OpenApiDotNetCodeGen;

/// <summary>
/// The value an operation answers when its outcome is the whole of what it produced. A stage that
/// walks a document answers <see cref="Value"/> on success, so its failure still travels as a
/// <see cref="Result{TValue, TError}"/> rather than as a thrown exception.
/// </summary>
internal readonly struct Unit
{
    /// <summary>The one value of the type: an operation that produced no value produced this.</summary>
    public static Unit Value => default;
}