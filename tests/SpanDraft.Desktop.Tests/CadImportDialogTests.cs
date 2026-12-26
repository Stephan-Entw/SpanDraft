using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The import window as the dialog of a project window: it opens with the chosen file, returns the section as it is shown, and never
/// drops corrections without a question.
/// </summary>
[Collection("Avalonia")]
public sealed class CadImportDialogTests
{
    private const string Plate = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20";

    private sealed class Import : IDisposable
    {
        private readonly DesktopControlEnvironment environment = new();
        private readonly UiCultureScope culture = new("de-DE");
        private readonly SynchronizationContext? before = SynchronizationContext.Current;
        private readonly string folder = Directory.CreateTempSubdirectory("spandraft-import-").FullName;

        internal Import(string file = "Platte 7.dxf", byte[]? content = null)
        {
            SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
            Owner = new Window { Width = 1300, Height = 800 };
            Owner.Show();
            string path = Path.Combine(folder, file);
            File.WriteAllBytes(path, content ?? CadProfileSelectionTests.Dxf(Plate));
            var storage = Owner.StorageProvider.TryGetFileFromPathAsync(new Uri(path));
            Until(() => storage.IsCompleted);
            Window = new CadImportPreviewWindow();
            Result = Window.ShowForAsync(Owner, storage.Result!);
            Until(() => Window.Model is { IsBusy: false, FileName: not null });
        }

        internal Window Owner { get; }
        internal CadImportPreviewWindow Window { get; }
        internal Task<ImportedSection?> Result { get; }

        internal void Prepare()
        {
            var model = Window.Model;
            model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
            _ = Window.PrepareAsync();
            Until(() => model.CanApply);
        }

        internal void Turn()
        {
            Window.Model.TurnLeftCommand.Execute(null);
            Until(() => !Window.Model.IsBusy);
        }

        internal void Press(string name)
        {
            var button = Window.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name);
            Assert.True(button.Command!.CanExecute(null), name);
            button.Command.Execute(null);
            Dispatcher.UIThread.RunJobs();
        }

        internal Window? Question => Window.OwnedWindows.SingleOrDefault(w => w.IsVisible);

        internal void Answer(string label)
        {
            Question!.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        internal static void Until(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done() && clock.Elapsed < TimeSpan.FromSeconds(5)) { Dispatcher.UIThread.RunJobs(); Thread.Yield(); }
            Assert.True(done());
        }

        public void Dispose()
        {
            Window.Close();
            Owner.Close();
            Dispatcher.UIThread.RunJobs();
            SynchronizationContext.SetSynchronizationContext(before);
            Directory.Delete(folder, recursive: true);
            culture.Dispose();
            environment.Dispose();
        }
    }

    [Fact]
    public void ApplyReturnsTheSectionAsItIsShownWithTheFileNameAndLocksOnlyItsOwner()
    {
        using var import = new Import();
        Assert.Same(import.Owner, import.Window.Owner);
        Assert.True(import.Window.IsDialog);
        Assert.Equal("CAD-Querschnitt importieren", import.Window.Title);
        import.Prepare();
        import.Turn();
        var shown = import.Window.Model.Section;
        import.Press("ApplyButton");

        Import.Until(() => import.Result.IsCompleted);
        Assert.Equal("Platte 7", import.Result.Result!.Name);
        Assert.Same(shown, import.Result.Result.Section);
        // Turned by a quarter, 100 × 60 mm stand upright.
        Assert.Equal(.06, SectionPreviewGeometryResolver.Of(shown)!.Width, 9);
        Assert.False(import.Window.IsVisible);
        Assert.Null(import.Question);
    }

    [Theory]
    [InlineData("CancelButton")]
    [InlineData("CloseMenuItem")]
    public void ClosingAsksOnlyWhereCorrectionsWouldBeLost(string way)
    {
        using (var untouched = new Import())
        {
            // A selected profile alone is found again with one click.
            untouched.Prepare();
            Assert.False(untouched.Window.MustAsk(WindowCloseReason.WindowClosing, isProgrammatic: false));
            Close(untouched);
            Import.Until(() => untouched.Result.IsCompleted);
            Assert.Null(untouched.Result.Result);
        }

        using var import = new Import();
        import.Prepare();
        import.Turn();
        Close(import);
        Assert.Contains("Platte 7.dxf", string.Concat(import.Question!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)));
        // Asking twice changes nothing.
        Close(import);
        import.Answer(Strings.Cancel);
        Assert.False(import.Result.IsCompleted);
        Assert.True(import.Window.IsVisible && import.Window.Model.CanApply);

        Close(import);
        import.Answer(Strings.Discard);
        Import.Until(() => import.Result.IsCompleted);
        Assert.Null(import.Result.Result);

        void Close(Import target)
        {
            if (way == "CancelButton") target.Press(way);
            else
            {
                target.Window.GetLogicalDescendants().OfType<MenuItem>().Single(m => m.Name == way).Command!.Execute(null);
                Dispatcher.UIThread.RunJobs();
            }
        }
    }

    [Fact]
    public void OnlyTheUsersOwnCloseIsHeldAndNeverAQuitOrTheEndOfTheSession()
    {
        using var import = new Import();
        import.Turn();
        Assert.True(import.Window.MustAsk(WindowCloseReason.WindowClosing, isProgrammatic: false));
        foreach (var reason in new[] { WindowCloseReason.ApplicationShutdown, WindowCloseReason.OSShutdown, WindowCloseReason.OwnerWindowClosing })
            Assert.False(import.Window.MustAsk(reason, isProgrammatic: false));
        Assert.False(import.Window.MustAsk(WindowCloseReason.WindowClosing, isProgrammatic: true));
    }

    [Fact]
    public void AnUnreadableFileIsReportedInTheWindowWhereAnotherOneCanBeOpened()
    {
        using var import = new Import("kaputt.dxf", "no drawing"u8.ToArray());
        Assert.True(import.Window.IsVisible && import.Window.Model.IsStatusError);
        Assert.False(import.Window.Model.ApplyCommand.CanExecute(null));
        Assert.True(import.Window.Model.OpenCommand.CanExecute(null));
        import.Press("CancelButton");
        Import.Until(() => import.Result.IsCompleted);
        Assert.Null(import.Result.Result);
    }

    [Fact]
    public void TheWindowOfTheHelpMenuStillHandsNothingOver()
    {
        using var drawing = new CadImportDrawing(Plate);
        drawing.Prepare();
        drawing.Press("ApplyButton");
        Assert.Equal(Strings.CadImportApplyNotConnected, drawing.Model.StatusText);
        Assert.True(drawing.Window.IsVisible);
    }
}
