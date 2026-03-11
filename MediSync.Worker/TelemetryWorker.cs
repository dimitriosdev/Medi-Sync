using System.Threading.Channels;
using MediSync.Infrastructure.Models;
using MediSync.Infrastructure.Repositories;
using MediSync.Worker.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MediSync.Worker;

/// <summary>
/// Background engine that consumes the bounded telemetry channel.
/// Processes records in parallel (up to 10 concurrent threads), enriches each record,
/// and delegates to EhrSyncService for resilient remote sync.
/// </summary>
public sealed class TelemetryWorker : BackgroundService
{
    private const int MaxDegreeOfParallelism = 10;

    private readonly ChannelReader<PatientTelemetry> _channelReader;
    private readonly IEhrSyncService _ehrSyncService;
    private readonly ISyncRepository _repository;
    private readonly ILogger<TelemetryWorker> _logger;

    public TelemetryWorker(
        Channel<PatientTelemetry> channel,
        IEhrSyncService ehrSyncService,
        ISyncRepository repository,
        ILogger<TelemetryWorker> logger)
    {
        _channelReader = channel.Reader;
        _ehrSyncService = ehrSyncService;
        _repository = repository;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("[WORKER] TelemetryWorker started — parallelism={MaxDegreeOfParallelism}",
            MaxDegreeOfParallelism);

        await Parallel.ForEachAsync(
            _channelReader.ReadAllAsync(stoppingToken),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxDegreeOfParallelism,
                CancellationToken = stoppingToken
            },
            async (telemetry, ct) => await ProcessAsync(telemetry, ct));

        _logger.LogInformation("[WORKER] TelemetryWorker stopped — channel closed");
    }

    private async Task ProcessAsync(PatientTelemetry telemetry, CancellationToken ct)
    {
        var record = new SyncRecord(
            RecordId: Guid.NewGuid().ToString(),
            PatientId: telemetry.PatientId,
            HeartRate: telemetry.HeartRate,
            OxygenLevel: telemetry.OxygenLevel,
            Timestamp: telemetry.Timestamp,
            ProcessedAt: DateTime.UtcNow,
            WorkerThreadId: Environment.CurrentManagedThreadId,
            SyncStatus: "Processing");

        _logger.LogInformation(
            "[WORKER] Processing | ThreadId={ThreadId} | PatientId={PatientId} | HeartRate={HeartRate} | O2={OxygenLevel}",
            record.WorkerThreadId, record.PatientId, record.HeartRate, record.OxygenLevel);

        await _ehrSyncService.SyncAsync(record);

        var succeeded = record.SyncStatus != "DeadLettered";
        if (succeeded)
        {
            var synced = record with { SyncStatus = "Success" };
            await _repository.SaveAsync(synced);

            _logger.LogInformation(
                "[WORKER] Synced | PatientId={PatientId} | RecordId={RecordId} | SyncStatus={SyncStatus}",
                synced.PatientId, synced.RecordId, synced.SyncStatus);
        }
    }
}
