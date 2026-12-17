using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Validity is immediate; the visible error appears after a typing pause of 500 ms or on leaving the field (reference §8).</summary>
public sealed partial class SectionDefinitionErrorTimingTests
{
    /// <summary>Deterministic time: timers fire only when the test advances the clock.</summary>
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Timer> _timers = [];
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(callback, state, dueTime); _timers.Add(timer); return timer;
        }
        public void Advance(int milliseconds)
        {
            foreach (var timer in _timers.ToArray()) timer.Advance(milliseconds);
        }
        private sealed class Timer(TimerCallback callback, object? state, TimeSpan due) : ITimer
        {
            private double _left = due.TotalMilliseconds; private bool _active = due != Timeout.InfiniteTimeSpan;
            public void Advance(int ms) { if (!_active) return; _left -= ms; if (_left <= 0) { _active = false; callback(state); } }
            public bool Change(TimeSpan dueTime, TimeSpan period) { _left = dueTime.TotalMilliseconds; _active = true; return true; }
            public void Dispose() => _active = false;
            public ValueTask DisposeAsync() { Dispose(); return default; }
        }
    }

    private static Length Mm(double v) => Length.FromMillimeters(v);

    private static SectionDefinitionViewModel Editor(bool library, ManualTime time, Func<string, bool>? nameTaken = null) => library
        ? new(saveTemplate: _ => Task.FromResult<string?>(null), mode: SectionEditorMode.LibraryEntry) { TimeSource = time, NameTaken = nameTaken }
        : new() { TimeSource = time, NameTaken = nameTaken };

    private static (SectionDefinitionViewModel Vm, ManualTime Time) Hollow(bool library, Func<string, bool>? nameTaken = null)
    {
        var time = new ManualTime();
        var vm = Editor(library, time, nameTaken);
        vm.StartWithForm(SectionEditorType.RectangularHollow);
        foreach (var (key, text) in new[] { ("b", "100"), ("h", "100"), ("t", "10"), ("r", "0") })
        {
            var input = vm.Parameters.Single(p => p.Key == key); input.PendingText = text; Assert.True(input.Commit());
        }
        Assert.True(vm.CanConfirm);
        return (vm, time);
    }

    private static SectionDefinitionInput Input(SectionDefinitionViewModel vm, string key) => vm.Parameters.Single(p => p.Key == key);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnInconsistentGeometryMarksTheOffendingFieldNotTheOneBeingTyped(bool library)
    {
        var time = new ManualTime();
        var vm = Editor(library, time);
        vm.StartWithForm(SectionEditorType.TSection);
        foreach (var (key, text) in new[] { ("h", "60"), ("b", "60"), ("tw", "70"), ("tf", "7") })
            { var input = Input(vm, key); input.PendingText = text; input.Commit(); }
        Input(vm, "r").PendingText = "0"; Input(vm, "r").Commit();      // the user is typing the radius, the web is the problem
        time.Advance(500);
        Assert.True(Input(vm, "tw").HasError); Assert.False(Input(vm, "r").HasError);
        Assert.StartsWith("tw: ", vm.FirstError);
        Assert.False(vm.CanConfirm);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnInvalidTextBlocksSavingAtOnceButItsErrorAppearsOnlyAfterThePause(bool library)
    {
        var (vm, time) = Hollow(library);
        Input(vm, "h").PendingText = "7x";
        Assert.False(vm.ConfirmCommand.CanExecute(null));          // validity is immediate
        Assert.Null(vm.FirstError); Assert.False(Input(vm, "h").HasError);
        time.Advance(499);
        Assert.Null(vm.FirstError);
        time.Advance(1);
        Assert.StartsWith("h: ", vm.FirstError);
        Assert.True(Input(vm, "h").HasError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AVisibleErrorStaysWhileInvalidAndGoesAtOnceWhenTheTextBecomesValid(bool library)
    {
        var (vm, time) = Hollow(library);
        Input(vm, "h").PendingText = "7x"; time.Advance(500);
        Assert.NotNull(vm.FirstError);
        Input(vm, "h").PendingText = "7xx";                        // still invalid: no flicker
        Assert.NotNull(vm.FirstError);
        Input(vm, "h").PendingText = "70";
        Assert.Null(vm.FirstError); Assert.False(Input(vm, "h").HasError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AQuickCorrectionRestartsThePauseSoTheErrorNeverShows(bool library)
    {
        var (vm, time) = Hollow(library);
        Input(vm, "h").PendingText = "7x"; time.Advance(300);
        Input(vm, "h").PendingText = "70"; time.Advance(1000);
        Assert.Null(vm.FirstError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnInconsistentSetShowsTheFirstFieldErrorAfterThePauseAndClearsWhenConsistent(bool library)
    {
        var (vm, time) = Hollow(library);
        Input(vm, "t").PendingText = "60";                         // wall thicker than half of the section
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.Null(vm.FirstError);
        time.Advance(500);
        Assert.Equal("t: " + Strings.SectionDefinitionThicknessError, vm.FirstError);
        Input(vm, "t").PendingText = "30";
        Assert.Null(vm.FirstError);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChangingTheFormWhileWaitingCancelsTheStaleReveal(bool library)
    {
        var (vm, time) = Hollow(library);
        Input(vm, "h").PendingText = "7x";
        vm.SelectForm(SectionEditorType.Rectangle);
        time.Advance(1000);
        Assert.Null(vm.FirstError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LeavingTheFieldRevealsTheErrorWithoutWaiting(bool library)
    {
        var (vm, _) = Hollow(library);
        Input(vm, "h").PendingText = "7x";
        Assert.True(!Input(vm, "h").Commit());
        Assert.StartsWith("h: ", vm.FirstError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReadableTextAfterARejectedOneShowsItsGeometryErrorUntilAnotherErrorOrAValidTextReplacesIt(bool library)
    {
        var (vm, time) = Hollow(library);
        var t = Input(vm, "t");
        var parseError = "t: " + Strings.PositiveInput; var geometryError = "t: " + Strings.SectionDefinitionThicknessError;
        t.PendingText = "abc"; Assert.False(t.Commit());
        Assert.Equal(parseError, vm.FirstError);

        t.PendingText = "60";
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        time.Advance(499);
        Assert.Null(vm.FirstError);
        time.Advance(1);
        Assert.Equal(geometryError, vm.FirstError);
        t.PendingText = "61";
        Assert.Equal(geometryError, vm.FirstError);

        t.PendingText = "xyz"; time.Advance(500);
        Assert.Equal(parseError, vm.FirstError);

        t.PendingText = "30";
        Assert.Null(vm.FirstError);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        Assert.True(t.HasParseError);                              // typing confirms nothing
        Assert.Equal(.01, t.ConfirmedValue!.Value, 12);
        Assert.True(t.Commit());
        Assert.False(t.HasParseError);
        Assert.Equal(.03, t.ConfirmedValue!.Value, 12);
    }

    [Fact]
    public void ATakenNameBlocksSavingAtOnceAndShowsItsMessageAfterThePauseOnly()
    {
        var (vm, time) = Hollow(true, name => name == "Vorhanden");
        vm.NameText = "Vorhanden";
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.Null(vm.NameMessage);
        time.Advance(500);
        Assert.Equal(Strings.LibraryNameTaken, vm.NameMessage);
        vm.NameText = "Frei";
        Assert.Null(vm.NameMessage);
        Assert.True(vm.CommitName());
        Assert.True(vm.ConfirmCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACommittedErrorGoesWithTheCorrectionAndComesBackWithTheRejectedText(bool library)
    {
        var (vm, _) = Hollow(library);
        Input(vm, "h").PendingText = "7x"; Assert.False(Input(vm, "h").Commit());
        Input(vm, "h").PendingText = "70";
        Assert.False(Input(vm, "h").HasError);
        Input(vm, "h").PendingText = "7x";
        Assert.True(Input(vm, "h").HasError);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARevealedErrorStaysWhenAnotherFieldIsConfirmed(bool library)
    {
        var (vm, time) = Hollow(library);
        Input(vm, "h").PendingText = "7x"; time.Advance(500);
        Input(vm, "b").PendingText = "120"; Assert.True(Input(vm, "b").Commit());
        Assert.True(Input(vm, "h").HasError);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TypedTextThatComesBackWithAFormOrAHistoryStepGetsItsPauseAgain(bool library)
    {
        var (vm, time) = Hollow(library);
        Input(vm, "h").PendingText = "7x";
        vm.SelectForm(SectionEditorType.Rectangle);
        vm.SelectForm(SectionEditorType.RectangularHollow);
        Assert.Null(vm.FirstError);
        time.Advance(500);
        Assert.StartsWith("h: ", vm.FirstError);
        Assert.True(vm.Undo());
        Assert.Null(vm.FirstError);
        Assert.True(vm.Redo());
        time.Advance(500);
        Assert.StartsWith("h: ", vm.FirstError);
    }

    /// <summary>A UI context that queues posted work, so a test can decide when (and whether) it still arrives.</summary>
    private sealed class QueueContext : SynchronizationContext
    {
        public List<(SendOrPostCallback Callback, object? State)> Queue { get; } = [];
        public override void Post(SendOrPostCallback d, object? state) => Queue.Add((d, state));
        public void Run() { var work = Queue.ToArray(); Queue.Clear(); foreach (var (callback, state) in work) callback(state); }
    }

    private static (SectionDefinitionViewModel Vm, ManualTime Time, QueueContext Ui) HollowOnQueuedContext(bool library)
    {
        var ui = new QueueContext(); var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(ui);
        try
        {
            var (vm, time) = Hollow(library);
            return (vm, time, ui);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRevealRunsInTheUiContextNotOnTheTimerThread(bool library)
    {
        var (vm, time, ui) = HollowOnQueuedContext(library);
        Input(vm, "h").PendingText = "7x"; time.Advance(500);
        Assert.Null(vm.FirstError);                 // the timer fired, but nothing changed yet: the work is queued for the UI
        Assert.Single(ui.Queue);
        ui.Run();
        Assert.StartsWith("h: ", vm.FirstError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReleaseAlreadyQueuedIsIgnoredAfterAFormChangeUndoOrClose(bool library)
    {
        foreach (var interrupt in new Action<SectionDefinitionViewModel>[]
            { vm => vm.SelectForm(SectionEditorType.Rectangle), vm => vm.CancelErrorReveal(), vm => Assert.True(vm.Undo()), vm => vm.CancelCommand.Execute(null),
              vm => Assert.True(vm.LoadTemplate(new SpanDraft.Core.Sections.Parametric.RectangularHollowSectionGeometry(Mm(80), Mm(60), Mm(5), Mm(0)), "Template")) })
        {
            var (vm, time, ui) = HollowOnQueuedContext(library);
            Input(vm, "h").PendingText = "7x"; time.Advance(500);
            Assert.Single(ui.Queue);
            interrupt(vm);
            ui.Run();
            Assert.Null(vm.FirstError);
        }
    }
}
