using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using SpanDraft.Desktop;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The isolation of the control tests: whatever a test leaves open or pending neither changes the behavior of a later test
/// nor stays in memory until the end of the process.
/// </summary>
[Collection("Avalonia")]
public sealed class DesktopControlEnvironmentTests
{
    [Fact]
    public void PendingLoadedEventsOfOneTestDoNotSuppressThoseOfTheNext()
    {
        // This test ends with an open window before the dispatcher ran the job that raises its Loaded event.
        using (new DesktopControlEnvironment()) new Window { Content = new Button() }.Show();

        using var environment = new DesktopControlEnvironment(); int loaded = 0;
        var window = new Window { Content = new Button() }; window.Loaded += (_, _) => loaded++;
        window.Show(); Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, loaded);
    }

    public enum Remains { UnshownWindow, OpenWindow, FocusedElement }

    [Theory]
    [InlineData(Remains.UnshownWindow)]
    [InlineData(Remains.OpenWindow)]
    [InlineData(Remains.FocusedElement)]
    public void AnEnvironmentIsReleasedWithEverythingATestLeftOpen(Remains remains)
    {
        WeakReference[] applications = [.. Enumerable.Range(0, 5).Select(_ => Use(remains))];
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        // Avalonia remembers the latest application, and static objects of its own the dispatcher they were created with.
        Assert.All(applications[1..^1], a => Assert.False(a.IsAlive));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Use(Remains remains)
    {
        using var environment = new DesktopControlEnvironment();
        var input = new TextBox();
        if (remains == Remains.UnshownWindow) _ = new MainWindow();
        else new Window { Content = input }.Show();
        if (remains == Remains.FocusedElement) { Dispatcher.UIThread.RunJobs(); Assert.True(input.Focus()); }
        return new(Application.Current);
    }

    [Fact]
    public void EveryEnvironmentUsesTheOneFontManagerOfTheProcess()
    {
        FontManager first, second;
        using (new DesktopControlEnvironment()) first = FontManager.Current;
        using (new DesktopControlEnvironment()) second = FontManager.Current;
        Assert.Same(first, second);
    }
}
