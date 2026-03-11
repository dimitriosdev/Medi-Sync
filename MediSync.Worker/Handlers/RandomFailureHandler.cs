using System.Net;

namespace MediSync.Worker.Handlers;

/// <summary>
/// DelegatingHandler that simulates ~30% failure rate on EHR requests.
/// Used to exercise Polly retry and circuit breaker policies in local development.
/// </summary>
public sealed class RandomFailureHandler : DelegatingHandler
{
    private static readonly Random Random = new();
    private const double FailureProbability = 0.30;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (Random.NextDouble() < FailureProbability)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                ReasonPhrase = "Simulated EHR service failure"
            });
        }

        return base.SendAsync(request, cancellationToken);
    }
}
