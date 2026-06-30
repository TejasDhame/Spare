using SparePartMatching.Core.Models;

namespace SparePartMatching.Api.Services;

public class MatchingJobState
{
    private readonly object _lock = new();
    private MatchingJobStatus _status = new(
        "Idle",
        false,
        false,
        false,
        null,
        null,
        null,
        null,
        null);

    public MatchingJobStatus GetStatus() => _status;

    public void SetRunning(string message)
    {
        lock (_lock)
        {
            _status = _status with { State = "Running", Message = message };
        }
    }

    public void SetIdle(MatchingJobStatus status)
    {
        lock (_lock)
            _status = status;
    }

    public void Update(Func<MatchingJobStatus, MatchingJobStatus> update)
    {
        lock (_lock)
            _status = update(_status);
    }
}
