using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using MediSync.Infrastructure.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MediSync.Infrastructure.Repositories;

/// <summary>
/// Production repository: persists SyncRecords to AWS DynamoDB.
/// Swap this in by setting Storage:UseDynamoDB = true in appsettings.json.
/// Replaces InMemorySyncRepository — no other code changes required.
///
/// Cost note: tables are provisioned at 5 RCU/5 WCU which falls within the
/// AWS DynamoDB permanent free tier (25 RCU/25 WCU). Zero charges expected.
/// </summary>
public sealed class DynamoDbSyncRepository : ISyncRepository
{
    private readonly IAmazonDynamoDB _client;
    private readonly string _telemetryTable;
    private readonly string _failedPacketsTable;
    private readonly ILogger<DynamoDbSyncRepository> _logger;

    public DynamoDbSyncRepository(
        IAmazonDynamoDB client,
        IConfiguration configuration,
        ILogger<DynamoDbSyncRepository> logger)
    {
        _client = client;
        _logger = logger;

        _telemetryTable = configuration["AWS:DynamoDB:TelemetryTable"]
            ?? throw new InvalidOperationException("AWS:DynamoDB:TelemetryTable is not configured.");

        _failedPacketsTable = configuration["AWS:DynamoDB:FailedPacketsTable"]
            ?? throw new InvalidOperationException("AWS:DynamoDB:FailedPacketsTable is not configured.");
    }

    public async Task SaveAsync(SyncRecord record)
    {
        await PutItemAsync(_telemetryTable, record);
        _logger.LogInformation(
            "[DYNAMO] Saved | Table={Table} | RecordId={RecordId} | PatientId={PatientId}",
            _telemetryTable, record.RecordId, record.PatientId);
    }

    public async Task SaveFailedAsync(SyncRecord record)
    {
        await PutItemAsync(_failedPacketsTable, record);
        _logger.LogWarning(
            "[DYNAMO] Dead-lettered | Table={Table} | RecordId={RecordId} | PatientId={PatientId}",
            _failedPacketsTable, record.RecordId, record.PatientId);
    }

    private async Task PutItemAsync(string tableName, SyncRecord record)
    {
        var request = new PutItemRequest
        {
            TableName = tableName,
            Item = new Dictionary<string, AttributeValue>
            {
                ["RecordId"]       = new() { S = record.RecordId },
                ["PatientId"]      = new() { S = record.PatientId },
                ["HeartRate"]      = new() { N = record.HeartRate.ToString() },
                ["OxygenLevel"]    = new() { N = record.OxygenLevel.ToString(CultureInfo.InvariantCulture) },
                ["Timestamp"]      = new() { S = record.Timestamp.ToString("O") },
                ["ProcessedAt"]    = new() { S = record.ProcessedAt.ToString("O") },
                ["WorkerThreadId"] = new() { N = record.WorkerThreadId.ToString() },
                ["SyncStatus"]     = new() { S = record.SyncStatus }
            }
        };

        await _client.PutItemAsync(request);
    }
}
