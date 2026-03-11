using MediSync.Infrastructure.Models;

namespace MediSync.Worker.Services;

public interface IEhrSyncService
{
    Task SyncAsync(SyncRecord record);
}
