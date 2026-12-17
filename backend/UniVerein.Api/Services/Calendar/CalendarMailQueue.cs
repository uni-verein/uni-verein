using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Serilog;

namespace UniVerein.Api.Services.Calendar;

public class CalendarMailQueue
{
    // Upper bound of waiting jobs, protects the memory when mails are produced faster than they can be sent.
    public const int MaxQueuedJobs = 1000;

    // Mails caused by one user's actions (invitations, changes, deletions) within MailLimitWindow. Further jobs are
    // dropped, the in-app notifications still exist. System mails like reminders are not limited.
    public const int MaxJobsPerActor = 30;
    public static readonly TimeSpan MailLimitWindow = TimeSpan.FromHours(1);

    // Optional cap of user-caused jobs per tenant within MailLimitWindow, 0 keeps it off.
    public const string TenantLimitConfigKey = "Calendar:Mail:MaxJobsPerTenantPerHour";

    private readonly Channel<CalendarMailJob> _channel = Channel.CreateBounded<CalendarMailJob>(
        new BoundedChannelOptions(MaxQueuedJobs) { FullMode = BoundedChannelFullMode.Wait });

    private readonly Dictionary<Guid, Queue<DateTimeOffset>> _actorJobs = new();
    private readonly Dictionary<Guid, Queue<DateTimeOffset>> _tenantJobs = new();
    private readonly int _maxJobsPerTenant;
    private readonly object _actorJobsLock = new();
    private readonly TimeProvider _timeProvider;

    public CalendarMailQueue(TimeProvider timeProvider, int maxJobsPerTenant = 0)
    {
        _timeProvider = timeProvider;
        _maxJobsPerTenant = maxJobsPerTenant;
    }

    // Returns false when the job was not queued because of a limit.
    public bool Enqueue(CalendarMailJob job)
    {
        if (job.UserIds.Count == 0)
            return false;

        if (job.ActorUserId is Guid actorId && !TryReserveSlots(actorId, job.TenantId))
        {
            Log.Warning("CalendarMailQueue: User {ActorId} or tenant {TenantId} reached the calendar mail limit per hour, mail dropped.",
                actorId, job.TenantId);
            return false;
        }

        if (_channel.Writer.TryWrite(job))
            return true;

        Log.Warning($"CalendarMailQueue: Queue is full ({MaxQueuedJobs} jobs), mail dropped.");
        return false;
    }

    public ValueTask<CalendarMailJob> DequeueAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAsync(cancellationToken);
    }

    public bool TryDequeue([MaybeNullWhen(false)] out CalendarMailJob job)
    {
        return _channel.Reader.TryRead(out job);
    }

    private bool TryReserveSlots(Guid actorId, Guid tenantId)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        lock (_actorJobsLock)
        {
            if (_actorJobs.Count > 100)
                RemoveExpiredActors(now);

            Queue<DateTimeOffset> actorTimes = GetWindow(_actorJobs, actorId, now);
            if (actorTimes.Count >= MaxJobsPerActor)
                return false;

            Queue<DateTimeOffset>? tenantTimes = null;
            if (_maxJobsPerTenant > 0)
            {
                tenantTimes = GetWindow(_tenantJobs, tenantId, now);
                if (tenantTimes.Count >= _maxJobsPerTenant)
                    return false;
            }

            actorTimes.Enqueue(now);
            tenantTimes?.Enqueue(now);
            return true;
        }
    }

    private static Queue<DateTimeOffset> GetWindow(Dictionary<Guid, Queue<DateTimeOffset>> jobs, Guid key, DateTimeOffset now)
    {
        if (!jobs.TryGetValue(key, out Queue<DateTimeOffset>? times))
        {
            times = new Queue<DateTimeOffset>();
            jobs[key] = times;
        }

        while (times.Count > 0 && now - times.Peek() >= MailLimitWindow)
            times.Dequeue();

        return times;
    }

    private void RemoveExpiredActors(DateTimeOffset now)
    {
        foreach (Guid id in _actorJobs.Where(x => x.Value.Count == 0 || now - x.Value.Last() >= MailLimitWindow)
                     .Select(x => x.Key).ToList())
            _actorJobs.Remove(id);
    }
}
