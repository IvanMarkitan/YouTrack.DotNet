using System.Net.Http.Headers;

namespace YouTrack.DotNet;

/// <summary>
/// Sends YouTrack's permanent token as a bearer token on every request of the client it is
/// attached to.
/// </summary>
/// <remarks>
/// The token is held by the handler instead of being written into the client's default headers,
/// and the registration that attaches the handler builds it, so one container can register the
/// client twice — another server, a rotated token — without one registration's credential
/// reaching the other's pipeline. A handler is built per pipeline, never reused.
/// </remarks>
public sealed class YouTrackBearerTokenHandler : DelegatingHandler
{
    private readonly string _permanentToken;

    /// <summary>Creates the handler that sends <paramref name="permanentToken"/>.</summary>
    /// <param name="permanentToken">A YouTrack permanent token.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="permanentToken"/> is empty or whitespace.
    /// </exception>
    public YouTrackBearerTokenHandler(string permanentToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

        _permanentToken = permanentToken;
    }

    /// <summary>Adds the bearer token to the request and hands it to the inner handler.</summary>
    /// <param name="request">The request to send.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>The response the rest of the pipeline produced.</returns>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _permanentToken);

        return base.SendAsync(request, cancellationToken);
    }
}