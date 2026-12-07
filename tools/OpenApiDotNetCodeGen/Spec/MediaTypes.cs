using System.Text.Json;

namespace OpenApiDotNetCodeGen;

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
/// The order a document's representations are taken in, best first. A reader compares two of these
/// and never arithmetic on them, so the order is a named set rather than a notation: a rank that
/// moves renames one member here instead of editing numbers at every comparison.
/// </summary>
internal enum MediaPreference
{
    /// <summary><c>application/json</c> itself, the representation a client asks for by default.</summary>
    ConcreteJson,

    /// <summary>A <c>+json</c> suffix, as concrete as JSON and read through the same syntax.</summary>
    JsonSuffix,

    /// <summary>A wildcard such as <c>*/*</c>, which names no representation of its own.</summary>
    Wildcard,

    /// <summary>A form body, structured but written by its own syntax.</summary>
    FormData,

    /// <summary>A multipart body.</summary>
    Multipart,

    /// <summary>A text body that is not JSON.</summary>
    Text,

    /// <summary>Opaque bytes, the last structured choice.</summary>
    Binary,

    /// <summary>Anything the generator does not know how to write.</summary>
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

    /// <summary>
    /// True for the problem document RFC 9457 defines, <c>application/problem+json</c>, and any
    /// <c>+problem+json</c> spelling of it: a failure body is read by that one shape whichever
    /// status carries it.
    /// </summary>
    public static bool IsProblem(string mediaType)
    {
        var bare = Bare(mediaType);
        return bare == "application/problem+json" ||
            bare.EndsWith("+problem+json", StringComparison.Ordinal);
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
    /// Classifies a representation, letting the schema say the payload is raw bytes. OpenAPI
    /// leaves the media type free for a <c>format: binary</c> string, so <c>image/png</c> is as
    /// binary as <c>application/octet-stream</c>. A JSON, form or multipart representation keeps
    /// its own kind, since those write the bytes through their own syntax.
    /// </summary>
    public static BodyKind KindOf(string mediaType, JsonElement schema)
    {
        var kind = KindOf(mediaType);
        return kind is BodyKind.Text or BodyKind.Other && SchemaTypes.IsBinary(schema)
            ? BodyKind.Binary
            : kind;
    }

    /// <summary>
    /// Orders the representations a document offers. Concrete JSON wins, then a <c>+json</c>
    /// suffix, a wildcard, form data, multipart, text, binary and finally anything else.
    /// </summary>
    public static MediaPreference Rank(string mediaType)
    {
        var bare = Bare(mediaType);
        if (bare == "application/json")
        {
            return MediaPreference.ConcreteJson;
        }

        // text/json is as concrete as application/json and is read as JSON, so it outranks a
        // wildcard; ranking it below one picked a media type KindOf then called Other.
        if (bare is "text/json" ||
            bare.EndsWith("+json", StringComparison.Ordinal) ||
            bare.EndsWith("*+json", StringComparison.Ordinal))
        {
            return MediaPreference.JsonSuffix;
        }

        if (bare == "*/*" || bare.EndsWith("/*", StringComparison.Ordinal))
        {
            return MediaPreference.Wildcard;
        }

        if (bare == "application/x-www-form-urlencoded")
        {
            return MediaPreference.FormData;
        }

        if (bare.StartsWith("multipart/", StringComparison.Ordinal))
        {
            return MediaPreference.Multipart;
        }

        if (bare.StartsWith("text/", StringComparison.Ordinal))
        {
            return MediaPreference.Text;
        }

        if (bare == "application/octet-stream")
        {
            return MediaPreference.Binary;
        }

        return MediaPreference.Other;
    }

    /// <summary>
    /// The media type to write on the wire: the bare type, since a <c>Content-Type</c> names one
    /// type and the transport writes the charset of the bytes it produces, or, for a wildcard
    /// that a <c>Content-Type</c> cannot carry, the concrete type the emitter writes for the kind.
    /// </summary>
    public static string Wire(string mediaType)
    {
        var bare = Bare(mediaType);
        if (!bare.Contains('*'))
        {
            return bare;
        }

        return KindOf(mediaType) switch
        {
            BodyKind.Json => "application/json",
            BodyKind.Form => "application/x-www-form-urlencoded",
            BodyKind.Multipart => "multipart/form-data",
            BodyKind.Text => "text/plain",
            _ => "application/octet-stream",
        };
    }
}