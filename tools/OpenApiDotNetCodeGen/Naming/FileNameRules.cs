namespace OpenApiDotNetCodeGen;

/// <summary>
/// The characters a generated file or folder name may not carry. The set is the one Windows reserves,
/// written out here rather than read from <c>Path.GetInvalidFileNameChars</c>, which answers for the
/// running host: <c>:</c> and <c>*</c> are legal on Unix, so a host-read set lets the same document
/// write a different path on different machines. Keeping the strict set means a name legal here is
/// legal everywhere.
/// </summary>
internal static class FileNameRules
{
    private const string Reserved = "<>:\"/\\|?*";

    /// <summary>True for a control character or one Windows reserves in a file name.</summary>
    public static bool IsReserved(char character) => character < ' ' || Reserved.Contains(character);

    /// <summary>True when <paramref name="value"/> carries a character <see cref="IsReserved"/> names.</summary>
    public static bool ContainsReserved(string value) => value.Any(IsReserved);
}
