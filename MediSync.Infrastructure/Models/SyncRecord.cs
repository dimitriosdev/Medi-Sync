namespace MediSync.Infrastructure.Models;

public record SyncRecord(
    string RecordId,
    string PatientId,
    int HeartRate,
    double OxygenLevel,
    DateTime Timestamp,
    DateTime ProcessedAt,
    int WorkerThreadId,
    string SyncStatus);
