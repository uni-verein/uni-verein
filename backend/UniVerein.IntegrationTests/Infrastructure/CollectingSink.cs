using Serilog.Core;
using Serilog.Events;

namespace UniVerein.IntegrationTests.Infrastructure;

internal class CollectingSink : ILogEventSink
{
    public List<LogEvent> Events { get; } = [];

    public void Emit(LogEvent logEvent)
    {
        Events.Add(logEvent);
    }
}
