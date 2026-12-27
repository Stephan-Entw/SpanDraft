using SpanDraft.Desktop.Persistence;

namespace SpanDraft.Desktop.Services;

/// <summary>
/// Runs the cleanup of the versions of one library in the background, some time after a save. Saves in quick succession ask
/// for one run together, a save always comes first, and nothing waits for the cleanup when the program ends: what it did
/// not do is done after the next start or save.
/// </summary>
internal sealed class LibraryMaintenance(LibraryFile file)
{
    /// <summary>The pause after the last save, and after a program start, which has more important work.</summary>
    internal static readonly TimeSpan AfterSave = TimeSpan.FromSeconds(2), AfterLoad = TimeSpan.FromSeconds(15);
    private const int Retries = 3;

    private readonly object _sync = new();
    private bool _requested;
    private TimeSpan _pause;

    /// <summary>The wait before a run; tests replace it.</summary>
    internal Func<TimeSpan, Task> Wait { get; set; } = Task.Delay;

    /// <summary>The run in progress or the last one.</summary>
    internal Task Current { get; private set; } = Task.CompletedTask;

    internal void Request(TimeSpan pause)
    {
        lock (_sync)
        {
            _pause = pause;
            if (_requested) return;
            _requested = true;
            if (Current.IsCompleted) Current = Task.Run(RunAsync);
        }
    }

    private async Task RunAsync()
    {
        for (int interrupted = 0; ;)
        {
            TimeSpan pause;
            lock (_sync) { _requested = false; pause = _pause; }
            await Wait(pause);
            // Another save came during the pause: the pause starts again.
            lock (_sync) if (_requested) continue;
            var outcome = await file.MaintainAsync();
            lock (_sync)
            {
                if (_requested) { interrupted = 0; continue; }
                if (outcome == LibraryMaintenanceOutcome.Interrupted && ++interrupted <= Retries) { _requested = true; continue; }
                // Decided under the lock, so a request either finds this run or starts a new one.
                Current = Task.CompletedTask;
                return;
            }
        }
    }
}
