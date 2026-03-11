using System.Collections.Concurrent;
using MediSync.Infrastructure.Models;

namespace MediSync.Infrastructure.Repositories;

public sealed class InMemorySyncRepository : ISyncRepository
{
    private readonly ConcurrentBag<SyncRecord> _synced = new();
    private readonly ConcurrentBag<SyncRecord> _failed = new();

    public IReadOnlyCollection<SyncRecord> Synced => _synced;
    public IReadOnlyCollection<SyncRecord> Failed => _failed;

    public Task SaveAsync(SyncRecord record)
    {
        _synced.Add(record);
        return Task.CompletedTask;
    }

    public Task SaveFailedAsync(SyncRecord record)
    {
        _failed.Add(record);
        return Task.CompletedTask;
    }
}
