using System.Threading.Channels;
using GitHubReviewBot.Services.Models;

namespace GitHubReviewBot.Services;

public sealed class SyncCoordinator
{
    private readonly Channel<bool> _triggerChannel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });

    private readonly Lock _statusLock = new();

    public bool IsSyncing { get; private set; }
    public DateTimeOffset? LastSyncStartedAt { get; private set; }
    public DateTimeOffset? LastSyncCompletedAt { get; private set; }
    public SyncSummary? LastSummary { get; private set; }
    public string? LastError { get; private set; }

    public void RequestImmediateSync() => _triggerChannel.Writer.TryWrite(true);

    public ValueTask WaitForTriggerAsync(CancellationToken ct) =>
        new(_triggerChannel.Reader.ReadAsync(ct).AsTask());

    public void MarkStarted()
    {
        lock (_statusLock)
        {
            IsSyncing = true;
            LastSyncStartedAt = DateTimeOffset.UtcNow;
            LastError = null;
        }
    }

    public void MarkCompleted(SyncSummary summary)
    {
        lock (_statusLock)
        {
            IsSyncing = false;
            LastSyncCompletedAt = DateTimeOffset.UtcNow;
            LastSummary = summary;
        }
    }

    public void MarkFailed(string error)
    {
        lock (_statusLock)
        {
            IsSyncing = false;
            LastSyncCompletedAt = DateTimeOffset.UtcNow;
            LastError = error;
        }
    }
}
