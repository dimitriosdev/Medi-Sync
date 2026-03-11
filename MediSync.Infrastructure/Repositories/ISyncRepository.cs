using MediSync.Infrastructure.Models;

namespace MediSync.Infrastructure.Repositories;

public interface ISyncRepository
{
    Task SaveAsync(SyncRecord record);
    Task SaveFailedAsync(SyncRecord record);
}
