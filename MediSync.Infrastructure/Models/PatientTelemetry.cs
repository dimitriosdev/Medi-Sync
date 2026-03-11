namespace MediSync.Infrastructure.Models;

public record PatientTelemetry(
    string PatientId,
    int HeartRate,
    double OxygenLevel,
    DateTime Timestamp);
