using System.Globalization;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The keys a document's <c>responses</c> map uses for the success it describes, read in one place
/// so that the loader, which takes one of them, and the linter, which follows it, cannot drift
/// apart. OpenAPI spells a success three ways — an exact code, the <c>2XX</c> range, or
/// <c>default</c> — and the boundary between a success and the rest is the same decision in both.
/// </summary>
internal static class ResponseStatus
{
    /// <summary>The key that answers every status the document does not name itself.</summary>
    public const string Default = "default";

    /// <summary>The key that describes every success status as one range.</summary>
    public const string SuccessRange = "2XX";

    /// <summary>The first status code the specification counts as a success.</summary>
    public const int FirstSuccess = 200;

    /// <summary>The last status code the specification counts as a success.</summary>
    public const int LastSuccess = 299;

    /// <summary>
    /// The exact success code <paramref name="key"/> names, or <see langword="null"/> when it names
    /// none. Read with <see cref="NumberStyles.None"/> so a sign, a space or a decimal point is not a
    /// status, and answered as a value so no caller declares an <c>out</c> one.
    /// </summary>
    public static int? SuccessCode(string key)
    {
        var parsed = int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var code) &&
            code is >= FirstSuccess and <= LastSuccess;
        return parsed ? code : null;
    }

    /// <summary>Whether <paramref name="key"/> is the success range, in whichever case it is written.</summary>
    public static bool IsSuccessRange(string key) =>
        key.Equals(SuccessRange, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a response key is one the generator reads — an exact success code, the <c>2XX</c>
    /// range or <c>default</c> — so a key naming anything else is a response the run leaves alone.
    /// </summary>
    public static bool IsSelectable(string key) =>
        key == Default || IsSuccessRange(key) || SuccessCode(key) is not null;
}