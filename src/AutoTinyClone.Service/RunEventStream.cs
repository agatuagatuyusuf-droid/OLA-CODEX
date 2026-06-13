using System.Collections.Concurrent;

using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Service;

public sealed class RunEventStream
{
    private readonly ConcurrentDictionary<string, List<RunEvent>> _eventsByRun = new(StringComparer.Ordinal);

    public void Append(string runId, string type, string message)
    {
        var events = _eventsByRun.GetOrAdd(runId, _ => new List<RunEvent>());
        lock (events)
        {
            events.Add(new RunEvent(runId, type, message, DateTimeOffset.UtcNow));
        }
    }

    public IReadOnlyList<RunEvent> GetEvents(string runId)
    {
        if (!_eventsByRun.TryGetValue(runId, out var events))
        {
            return Array.Empty<RunEvent>();
        }

        lock (events)
        {
            return events.ToArray();
        }
    }

    public IReadOnlyList<RunEvent> GetAllEvents()
    {
        return _eventsByRun.Values.SelectMany(events =>
        {
            lock (events)
            {
                return events.ToArray();
            }
        }).OrderBy(runEvent => runEvent.Timestamp).ToArray();
    }
}