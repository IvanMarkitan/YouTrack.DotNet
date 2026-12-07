namespace YouTrack.DotNet;

/// <summary>
/// The details the document states about each security scheme its operations name, so a
/// caller can read how a credential is obtained instead of treating every scheme as a
/// bearer token.
/// </summary>
public static class YouTrackSecuritySchemes
{
    /// <summary>The <c>permanentToken</c> scheme: http.</summary>
    public static class PermanentToken
    {
        /// <summary>The <c>bearerFormat</c> the document names.</summary>
        public const string BearerFormat = "YouTrack permanent token";
    }
}