using System.Net;
using System.Net.Http.Json;
using MediSync.Infrastructure.Models;
using MediSync.Infrastructure.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.CircuitBreaker;
using Polly.Extensions.Http;
using Polly.Wrap;

namespace MediSync.Worker.Services;

/// <summary>
/// Syncs a processed telemetry record to the remote EHR API.
/// Wraps the HTTP call in a Polly AsyncPolicyWrap:
///   Fallback → Retry (3x exponential backoff) → Circuit Breaker (5 failures / 30s break)
/// </summary>
public sealed class EhrSyncService : IEhrSyncService
{
    private const string EhrClientName = "EhrClient";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ISyncRepository _repository;
    private readonly ILogger<EhrSyncService> _logger;
    private readonly AsyncPolicyWrap<HttpResponseMessage> _policy;
    private readonly ICircuitBreakerPolicy _circuitBreaker;
    private readonly string _ehrSyncUrl;

    public EhrSyncService(
        IHttpClientFactory httpClientFactory,
        ISyncRepository repository,
        IConfiguration configuration,
        ILogger<EhrSyncService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _repository = repository;
        _logger = logger;
        _ehrSyncUrl = configuration["EHR:SyncUrl"]
            ?? throw new InvalidOperationException("EHR:SyncUrl is not configured.");
        (_policy, _circuitBreaker) = BuildPolicy();
    }

    public async Task SyncAsync(SyncRecord record)
    {
        var context = new Context
        {
            ["PatientId"] = record.PatientId,
            ["Record"] = record
        };

        await _policy.ExecuteAsync(async (ctx) =>
        {
            var client = _httpClientFactory.CreateClient(EhrClientName);
            return await client.PostAsJsonAsync(_ehrSyncUrl, record);
        }, context);
    }

    private (AsyncPolicyWrap<HttpResponseMessage>, ICircuitBreakerPolicy) BuildPolicy()
    {
        var retryPolicy = HttpPolicyExtensions
            .HandleTransientHttpError()
            .WaitAndRetryAsync(
                retryCount: 3,
                sleepDurationProvider: attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)), // 2s, 4s, 8s
                onRetry: (outcome, delay, attempt, context) =>
                {
                    context.TryGetValue("PatientId", out var patientId);
                    _logger.LogWarning(
                        "[RETRY] Attempt={Attempt} | Delay={Delay}s | PatientId={PatientId} | CircuitState={CircuitState}",
                        attempt, delay.TotalSeconds, patientId, "Closed");
                });

        var circuitBreaker = HttpPolicyExtensions
            .HandleTransientHttpError()
            .CircuitBreakerAsync(
                handledEventsAllowedBeforeBreaking: 5,
                durationOfBreak: TimeSpan.FromSeconds(30),
                onBreak: (outcome, duration) =>
                    _logger.LogError(
                        "[CIRCUIT] CLOSED → OPEN | BreakDuration={Duration}s | Reason={Reason}",
                        duration.TotalSeconds,
                        outcome.Exception?.Message ?? outcome.Result?.ReasonPhrase),
                onReset: () =>
                    _logger.LogInformation("[CIRCUIT] HALF-OPEN → CLOSED | Remote EHR recovered"),
                onHalfOpen: () =>
                    _logger.LogInformation("[CIRCUIT] OPEN → HALF-OPEN | Testing remote EHR"));

        var fallback = Policy<HttpResponseMessage>
            .Handle<Exception>()
            .FallbackAsync(
                fallbackValue: new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                onFallbackAsync: async (outcome, context) =>
                {
                    context.TryGetValue("PatientId", out var patientId);

                    var circuitState = _circuitBreaker.CircuitState.ToString();

                    _logger.LogError(
                        "[FALLBACK] Dead-lettering record | PatientId={PatientId} | CircuitState={CircuitState} | Reason={Reason}",
                        patientId, circuitState,
                        outcome.Exception?.Message ?? outcome.Result?.ReasonPhrase);

                    if (context.TryGetValue("Record", out var recordObj) && recordObj is SyncRecord record)
                        await _repository.SaveFailedAsync(record with { SyncStatus = "DeadLettered" });
                });

        // Policy execution order (outer → inner → actual call):
        //   Fallback → Circuit Breaker → Retry → HTTP call
        // When circuit opens, BrokenCircuitException bypasses retry and hits fallback directly.
        var wrap = Policy.WrapAsync(fallback, circuitBreaker, retryPolicy);

        return (wrap, circuitBreaker);
    }
}
