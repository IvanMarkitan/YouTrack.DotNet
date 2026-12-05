namespace OpenApiDotNetCodeGen.Cli;

/// <summary>
/// Paints a status label only where a reader can see it. Output redirected to a file or a pipe, a
/// terminal that names itself <c>dumb</c>, and a set <c>NO_COLOR</c> all keep the text plain, so a
/// log, a pipeline and a test capture read exactly the bytes they read before.
/// </summary>
internal static class CliStyle
{
    private const string Red = "\u001b[31m";
    private const string Yellow = "\u001b[33m";
    private const string Green = "\u001b[32m";
    private const string Reset = "\u001b[0m";

    private const int LabelWidth = 12;

    /// <summary>Whether this process may paint at all, decided once from the terminal it writes to.</summary>
    internal static bool Enabled { get; } = Detect();

    /// <summary>
    /// A label padded to the twelve columns every status line starts with, painted by severity: red
    /// for a failure, yellow for a warning, green for a repair. A word the table does not name, a
    /// writer that is not one of the console streams, and a disabled process stay plain.
    /// </summary>
    internal static string Label(string word, TextWriter? writer = null, bool? color = null)
    {
        var head = $"{word}:";
        var tail = new string(' ', Math.Max(0, LabelWidth - head.Length));
        var paint = word switch
        {
            "error" or "aborted" or "invalid" => Red,
            "warning" => Yellow,
            "fixed" => Green,
            _ => null,
        };

        return paint is null || !(color ?? (Enabled && IsConsole(writer)))
            ? head + tail
            : paint + head + Reset + tail;
    }

    private static bool IsConsole(TextWriter? writer) =>
        writer is null || ReferenceEquals(writer, Console.Out) || ReferenceEquals(writer, Console.Error);

    private static bool Detect()
    {
        if (Console.IsOutputRedirected)
        {
            return false;
        }

        if (Environment.GetEnvironmentVariable("NO_COLOR") is { Length: > 0 })
        {
            return false;
        }

        return !string.Equals(
            Environment.GetEnvironmentVariable("TERM"),
            "dumb",
            StringComparison.OrdinalIgnoreCase);
    }
}