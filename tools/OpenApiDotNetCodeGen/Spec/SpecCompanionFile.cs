namespace OpenApiDotNetCodeGen;

/// <summary>
/// The files that belong beside a document rather than inside the output tree. A model-domain rule
/// list is one: it describes the product, so it is named after the platform and a new version of the
/// same API finds the rules the last one was curated with.
/// </summary>
internal static class SpecCompanionFile
{
    /// <summary>
    /// The rule file beside <paramref name="specPath"/>. The platform is the file stem without its
    /// <c>_&lt;version&gt;</c> tail, the split <c>refresh</c> uses when it names a download, so
    /// <c>YouTrack_2026.3.json</c> pairs with <c>YouTrack.model-domains.json</c>.
    /// </summary>
    public static string ModelDomains(string specPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(specPath))!;
        return Path.Combine(directory, Platform(specPath) + ".model-domains.json");
    }

    private static string Platform(string specPath)
    {
        var stem = Path.GetFileNameWithoutExtension(specPath);
        var underscore = stem.LastIndexOf('_');
        if (underscore <= 0)
        {
            return stem;
        }

        var tail = stem[(underscore + 1)..];
        var digits = tail.Length > 0 && tail[0] is 'v' or 'V' ? tail[1..] : tail;
        return digits.Length > 0 && char.IsDigit(digits[0]) ? stem[..underscore] : stem;
    }
}