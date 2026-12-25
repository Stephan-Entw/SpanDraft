using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia.Threading;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Holds the steps in the background until it is opened and records them.</summary>
internal sealed class CadWorkGate : IDisposable
{
    private readonly ManualResetEventSlim open = new();
    private readonly ConcurrentQueue<CadImportWork> started = new();
    private readonly CadImportWorkspaceViewModel model;
    private int most;

    internal CadWorkGate(CadImportWorkspaceViewModel model, CadImportWork? held = null)
    {
        this.model = model;
        int inside = 0;
        model.WorkStarting = (kind, _) =>
        {
            most = Math.Max(most, Interlocked.Increment(ref inside));
            started.Enqueue(kind);
            // Deliberately without the cancellation: a step in progress can only stop between two parts of its work.
            bool released = held is { } only && only != kind || open.Wait(TimeSpan.FromSeconds(20));
            Interlocked.Decrement(ref inside);
            if (!released) throw new TimeoutException("The gate was never opened.");
            if (Fails && (held is null || held == kind)) throw new InvalidOperationException("held back");
        };
    }

    /// <summary>Whether a held step fails instead of doing its work.</summary>
    internal bool Fails { get; set; }
    internal CadImportWork[] Started => [.. started];
    internal int MostAtOnce => most;
    internal void Open() => open.Set();

    internal void WaitUntil(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        Assert.True(done(), "The expected state did not occur.");
    }

    public void Dispose()
    {
        open.Set();
        model.WorkStarting = null;
    }
}
