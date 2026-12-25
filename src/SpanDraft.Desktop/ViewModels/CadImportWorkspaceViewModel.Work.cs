using System.Collections.Immutable;
using System.Diagnostics;
using Avalonia.Threading;
using SpanDraft.Desktop.Resources;
using SpanDraft.Engineering;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

internal enum CadImportWork { Read, Place, Prepare }

/// <summary>
/// The work in the background. Only one step runs at a time: reading a file, placing the drawing with its additions, or
/// preparing the selection. A change withdraws the result at once and cancels what it makes useless. When the running step has
/// ended, the next one starts from the latest state, so any number of quick changes needs one more run and nothing overtakes.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    // A run the user did not ask for stays silent while it is short.
    private static readonly TimeSpan SilentRun = TimeSpan.FromMilliseconds(250);
    private Task running = Task.CompletedTask;
    private CancellationTokenSource? active;
    private CadImportWork work;
    // What waits for the running step: a file to read, or the preparation of the current state.
    private Func<Task>? reading;
    private bool queued;
    private bool silent, stopped;
    private int silentPeriod;
    private long revision, activeRevision;
    private ImmutableArray<RawEntity> placing = [];

    /// <summary>Called on the background thread before each step, so that tests can hold or fail it.</summary>
    internal Action<CadImportWork, CancellationToken>? WorkStarting { get; set; }

    /// <summary>All work in progress, including what waits for it.</summary>
    internal Task Running => running;

    // The drawing on display lacks the latest additions, or still shows removed ones.
    private bool PlacementPending => session is not null && !Same(additions, placedAdditions);

    /// <summary>
    /// Prepares the selection because the user asked for it. This starts a new round: the solved places of the last one are
    /// dropped, and the first place that needs attention is shown.
    /// </summary>
    /// <param name="keepView">Whether the finished section leaves the visible area as it is.</param>
    /// <param name="quietly">Whether it stays silent while it is short, because a choice in the drawing started it.</param>
    internal Task PrepareAsync(bool keepView = false, bool quietly = false)
    {
        if (session is null || closed)
            return Task.CompletedTask;
        inputPending = false;
        CloseReview();
        problems = [];
        NotifyProblems();
        showFirstProblem = true;
        this.keepView = keepView;
        // The same inputs are being prepared already.
        if (active is { IsCancellationRequested: false } && work == CadImportWork.Prepare && activeRevision == revision)
        {
            if (!silent) return Task.CompletedTask;
            Settle();
            return running;
        }
        queued = true;
        return Run(automatic: quietly);
    }

    /// <summary>What has been calculated belongs to an earlier state. A placement that is still right goes on.</summary>
    private void Supersede()
    {
        revision++;
        if (work == CadImportWork.Prepare || work == CadImportWork.Place && !Same(placing, additions))
            active?.Cancel();
    }

    private Task Run(bool automatic)
    {
        if (active is not null)
        {
            if (!automatic) Settle();
            return running;
        }
        silent = automatic;
        if (silent)
        {
            Notify(nameof(ShowsOutdated));
            // The time counts from the first of several steps, so that a series of changes does not hide a long calculation.
            int period = ++silentPeriod;
            DispatcherTimer.RunOnce(() => { if (period == silentPeriod && active is not null) Settle(); }, SilentRun);
        }
        running = StartAsync();
        if (active is null) silent = false;
        return running;
    }

    private Task StartAsync()
    {
        if (closed) return Task.CompletedTask;
        if (reading is { } read)
        {
            reading = null;
            return read();
        }
        if (PlacementPending) return PlaceAsync();
        if (!queued) return Task.CompletedTask;
        queued = false;
        return PrepareSelectionAsync();
    }

    private Task PrepareSelectionAsync()
    {
        if (!TryScale(out var drawingScale))
            return InputRequired(Strings.CadImportInputScale);
        if (!TryTolerance(_contourTolerance, out double contour) ||
            !TryTolerance(_connectionTolerance, out double connection) ||
            !TryTolerance(_planeTolerance, out double plane))
            return InputRequired(Strings.CadImportInputTolerance);
        var selection = selected.ToImmutableHashSet();
        if (selection.Count == 0)
            return InputRequired(Strings.CadImportInputSelection);
        following = true;
        var placed = session = session!.WithParameters(new CadImportParameters(contour));
        var decisions = new CadImportDecisions
        {
            SelectedElements = selection, Revision = placed.Revision,
        };
        var tolerances = new CadPreparationTolerances(connection, plane);
        var decided = gapDecisions;
        var orientation = Pose.Orientation;
        if (!silent) ResetResult();
        long input = activeRevision = revision;
        return RunInBackground(CadImportWork.Prepare, Strings.CadImportPhasePrepare, () => input == revision, (token, report) =>
        {
            var watch = Stopwatch.StartNew();
            var phases = new PhaseReporter(report);
            CadPreparationApproval? approval = null;
            var measured = CadSectionMeasurement.ImportAutomatic(placed, decisions, drawingScale, tolerances, null, phases, token);
            // Decisions belong to the two ends they were made for. The plan names them again for the current selection.
            if (measured.Geometry.Candidate?.Preparation is { } found && Approval(found, decided) is { } decision)
            {
                approval = decision;
                measured = CadSectionMeasurement.ImportAutomatic(placed, decisions, drawingScale, tolerances, approval, phases, token);
            }
            var elapsed = watch.Elapsed;
            return (measured, approval, elapsed, turned: measured.Section is { } section ? TryOrient(section, orientation) : null);
        }, result =>
        {
            turnedInBackground = result.measured.Section is { } source ? (source, orientation, result.turned) : null;
            ShowResult(result.measured, result.elapsed, contour, connection, result.approval);
        });
    }

    private Task InputRequired(string message)
    {
        silent = showFirstProblem = false;
        ResetResult();
        SetOutcome(Strings.CadImportInputTitle, message, CadImportTone.Warning);
        ShowDiagnostics();
        return Task.CompletedTask;
    }

    /// <param name="current">Whether the result still belongs to the state of the window. Otherwise it is dropped.</param>
    private async Task RunInBackground<T>(CadImportWork kind, string text, Func<bool> current,
        Func<CancellationToken, IProgress<string>, T> calculate, Action<T> publish)
    {
        using var cancellation = new CancellationTokenSource();
        (active, work) = (cancellation, kind);
        if (!silent)
        {
            IsBusy = true;
            StatusText = text;
            CancelRunCommand.Refresh();
        }
        var report = new UiProgress(message =>
        {
            if (active == cancellation && !closed && current() && !cancellation.IsCancellationRequested && !silent)
                StatusText = message;
        });
        bool published = false;
        try
        {
            var result = await Task.Run(() =>
            {
                WorkStarting?.Invoke(kind, cancellation.Token);
                return calculate(cancellation.Token, report);
            }, cancellation.Token);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (closed || !current() || cancellation.IsCancellationRequested) return;
                // The answer is here: a notice that it takes longer would withdraw it, and nothing would bring it back.
                if (kind == CadImportWork.Prepare) silent = false;
                publish(result);
                published = true;
            });
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (closed || !current()) return;
                if (kind == CadImportWork.Place) RevertUnplaced();
                queued = false;
                ResetResult();
                ShowState();
                SetOutcome(Strings.CadImportBlockedTitle, Strings.CadImportBlockError, CadImportTone.Error);
                ShowDiagnostics(ex.Message);
            });
        }
        finally
        {
            Task next = Task.CompletedTask;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                active = null;
                string? final = null;
                if (stopped && published && kind != CadImportWork.Place) stopped = false; // it came too late for this step
                if (stopped)
                {
                    // The user stopped everything that was going on, also what waited for it. Nothing unplaced remains.
                    (stopped, queued, reading) = (false, false, null);
                    RevertUnplaced();
                    ShowState();
                    SetOutcome(final = Strings.CadImportCancelled, null, CadImportTone.Neutral);
                }
                else
                {
                    next = StartAsync();
                    if (active is not null) return;
                }
                silent = false;
                IsBusy = false;
                ShowHoles();
                StatusText = final ?? OutcomeStatus ?? IdleStatus;
                CancelRunCommand.Refresh();
                Notify(nameof(CanApply)); Notify(nameof(ShowsOutdated));
            });
            await next;
        }
    }

    /// <summary>Silent work takes longer than a moment, or the user asked for it meanwhile: say what is going on.</summary>
    internal void Settle()
    {
        if (!silent) return;
        silent = false;
        if (queued || following)
        {
            ResetResult();
            SetOutcome(Strings.CadImportChecking, null, CadImportTone.Neutral);
        }
        IsBusy = true;
        StatusText = work == CadImportWork.Place ? Strings.CadImportPhasePlace : Strings.CadImportPhasePrepare;
        Notify(nameof(ShowsOutdated));
        CanvasChanged();
    }

    private void CancelRun()
    {
        stopped = true;
        active?.Cancel();
        CancelRunCommand.Refresh();
        StatusText = Strings.CadImportCancelRequested;
    }

    private sealed class UiProgress(Action<string> update) : IProgress<string>
    {
        public void Report(string value) => Dispatcher.UIThread.Post(() => update(value));
    }

    private sealed class PhaseReporter(IProgress<string> progress) : IProgress<CadImportPhase>
    {
        public void Report(CadImportPhase value) => progress.Report(value switch
        {
            CadImportPhase.Analyze => Strings.CadImportPhaseAnalyze,
            CadImportPhase.Plane => Strings.CadImportPhasePlane,
            CadImportPhase.Connections => Strings.CadImportPhaseConnections,
            CadImportPhase.Conversion => Strings.CadImportPhaseConversion,
            CadImportPhase.Topology => Strings.CadImportPhaseTopology,
            CadImportPhase.Core => Strings.CadImportPhaseCore,
            _ => Strings.CadImportPhasePrepare,
        });
    }
}
