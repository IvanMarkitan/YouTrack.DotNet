namespace YouTrack.DotNet.Generator;

/// <summary>How a request or response body is written on the wire.</summary>
internal enum BodyKind
{
    Json,
    Form,
    Text,
    Binary,
    Multipart,
    Other,
}

/// <summary>
/// Classifies and ranks media types. A document may offer several representations; the reader
/// picks one deterministically, preferring JSON and then the structured <c>+json</c> suffix.
/// </summary>
internal static class MediaTypes
{
    /// <summary>The media type without parameters, lowercase.</summary>
    public static string Bare(string mediaType)
    {
        var separator = mediaType.IndexOf(';');
        return (separator < 0 ? mediaType : mediaType[..separator]).Trim().ToLowerInvariant();
    }

    public static bool IsJson(string mediaType)
    {
        var bare = Bare(mediaType);
        return bare is "application/json" or "text/json" or "*/*" ||
            bare.EndsWith("+json", StringComparison.Ordinal) ||
            bare.EndsWith("*+json", StringComparison.Ordinal);
    }

    public static BodyKind KindOf(string mediaType)
    {
        var bare = Bare(mediaType);
        if (IsJson(mediaType))
        {
            return BodyKind.Json;
        }

        if (bare == "application/x-www-form-urlencoded")
        {
            return BodyKind.Form;
        }

        if (bare.StartsWith("multipart/", StringComparison.Ordinal))
        {
            return BodyKind.Multipart;
        }

        if (bare.StartsWith("text/", StringComparison.Ordinal))
        {
            return BodyKind.Text;
        }

        if (bare == "application/octet-stream")
        {
            return BodyKind.Binary;
        }

        return BodyKind.Other;
    }

    /// <summary>
    /// Orders the representations a document offers. Concrete JSON wins, then a <c>+json</c>
    /// suffix, a wildcard, form data, multipart, text, binary and finally anything else.
    /// </summary>
    public static int Rank(string mediaType)
    {
        var bare = Bare(mediaType);
        if (bare == "application/json")
        {
            return 0;
        }

        if (bare.EndsWith("+json", StringComparison.Ordinal) ||
            bare.EndsWith("*+json", StringComparison.Ordinal))
        {
            return 1;
        }

        if (bare == "*/*" || bare.EndsWith("/*", StringComparison.Ordinal))
        {
            return 2;
        }

        if (bare == "text/json")
        {
            return 3;
        }

        if (bare == "application/x-www-form-urlencoded")
        {
            return 4;
        }

        if (bare.StartsWith("multipart/", StringComparison.Ordinal))
        {
            return 5;
        }

        if (bare.StartsWith("text/", StringComparison.Ordinal))
        {
            return 6;
        }

        if (bare == "application/octet-stream")
        {
            return 7;
        }

        return 8;
    }
}