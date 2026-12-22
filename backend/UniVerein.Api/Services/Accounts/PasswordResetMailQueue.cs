using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Serilog;
using UniVerein.Api.Security;

namespace UniVerein.Api.Services.Accounts;

public class PasswordResetMailQueue
{
    public const int MaxQueuedJobs = 1000;

    private readonly Channel<PasswordResetMailJob> _channel = Channel.CreateBounded<PasswordResetMailJob>(
        new BoundedChannelOptions(MaxQueuedJobs) { FullMode = BoundedChannelFullMode.Wait });
    private readonly Dictionary<Guid, DateTimeOffset> _lastQueued = new();
    private readonly object _lastQueuedLock = new();
    private readonly TimeProvider _timeProvider;
    private readonly AccountTokenOptions _options;

    public PasswordResetMailQueue(TimeProvider timeProvider, AccountTokenOptions options)
    {
        _timeProvider = timeProvider;
        _options = options;
    }

    public bool Enqueue(PasswordResetMailJob job)
    {
        if (!TryReserveSlot(job.UserId))
            return false;

        if (_channel.Writer.TryWrite(job))
            return true;

        ReleaseSlot(job.UserId);
        Log.Warning("PasswordResetMailQueue: Enqueue -> Queue is full ({MaxQueuedJobs} jobs), mail dropped.", MaxQueuedJobs);
        return false;
    }

    public ValueTask<PasswordResetMailJob> DequeueAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAsync(cancellationToken);
    }

    public bool TryDequeue(out PasswordResetMailJob? job)
    {
        return _channel.Reader.TryRead(out job);
    }

    public void Clear()
    {
        while (_channel.Reader.TryRead(out _))
        {
        }

        lock (_lastQueuedLock)
            _lastQueued.Clear();
    }

    private void ReleaseSlot(Guid userId)
    {
        lock (_lastQueuedLock)
            _lastQueued.Remove(userId);
    }

    private bool TryReserveSlot(Guid userId)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        lock (_lastQueuedLock)
        {
            if (_lastQueued.Count > 100)
            {
                foreach (Guid id in _lastQueued.Where(x => now - x.Value >= _options.PasswordResetMailInterval).Select(x => x.Key).ToList())
                    _lastQueued.Remove(id);
            }

            if (_lastQueued.TryGetValue(userId, out DateTimeOffset last) && now - last < _options.PasswordResetMailInterval)
                return false;

            _lastQueued[userId] = now;
            return true;
        }
    }
}
