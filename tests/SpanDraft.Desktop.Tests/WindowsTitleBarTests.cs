using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Platforms.Windows;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The one-row title bar of a real workspace window; caption buttons and dragging are checked on Windows.</summary>
[Collection("Avalonia")]
public sealed class WindowsTitleBarTests : IDisposable
{
    private readonly DesktopControlEnvironment _environment = new();
    private readonly MainWindow _window;
    private readonly MainWindowViewModel _main;
    private readonly WindowsTitleBar _bar;
    private readonly Menu _menu;

    public WindowsTitleBarTests()
    {
        var files = new Files();
        _window = TestHosts.Initialized(new DesktopApplicationHost(new(files, new(files, "settings"), UserSettings.Default)))
            .Workspaces.CreateInitial().Window;
        _bar = _window.AttachTitleBar();
        DesktopControlEnvironment.ShowInitialized(_window);
        _main = Assert.IsType<MainWindowViewModel>(_window.DataContext);
        _menu = _window.FindControl<Menu>("MainMenu")!;
        Arrange(1100);
    }

    public void Dispose() => _environment.Dispose();

    [Fact]
    public void HoldsTheMenuInOneRowAboveTheContent()
    {
        Assert.True(_window.ExtendClientAreaToDecorationsHint);
        Assert.Contains(_menu, _bar.GetVisualDescendants());
        Assert.Single(_window.GetVisualDescendants().OfType<Menu>());
        Assert.Equal(38, _bar.Bounds.Height);
        Assert.Equal(0, Top(_bar));
        Assert.Equal(38, Top(_window.FindControl<ContentControl>("WorkspaceContent")!));
        foreach (var item in _menu.Items.OfType<MenuItem>())
        {
            Assert.Equal(13, item.FontSize);
            Assert.Equal(new Thickness(9, 5), item.Padding);
            Assert.True(item.Bounds.Height < _bar.Bounds.Height);
        }
        Assert.Equal(12, _bar.DocumentName.FontSize);
        Assert.Equal(WindowDecorationsElementRole.TitleBar, WindowDecorationProperties.GetElementRole(_bar));
        Assert.Equal(WindowDecorationsElementRole.User, WindowDecorationProperties.GetElementRole(_menu));
    }

    [Theory]
    [InlineData("beam.spandraft")]
    [InlineData("a-very-long-project-file-name-that-cannot-fit-into-the-title-bar-of-a-window-at-its-minimum-width-of-1100-pixels-without-being-trimmed-somewhere.spandraft")]
    public void CentersTheDocumentNameBetweenMenuAndCaptionButtons(string name)
    {
        _window.Title = name + " — SpanDraft";
        Arrange(1100);
        var text = _bar.DocumentName;
        Assert.Equal(name, text.Text);
        double left = text.TranslatePoint(default, _window)!.Value.X, right = left + text.Bounds.Width;
        Assert.InRange((left + right) / 2, 549, 551);
        Assert.True(left > _menu.TranslatePoint(new(_menu.Bounds.Width, 0), _window)!.Value.X);
        Assert.True(right < 1100 - WindowsTitleBar.CaptionButtonsWidth);
    }

    [Fact]
    public void EditorOverlayStartsBelowAndBlocksOnlyTheMenu()
    {
        var overlay = _window.FindControl<ContentControl>("EditorOverlay")!;
        overlay.IsVisible = true;
        Arrange(1100);
        Assert.Equal(38, Top(overlay));
        Assert.False(_menu.IsEffectivelyEnabled);
        Assert.True(_bar.IsEffectivelyEnabled);
        overlay.IsVisible = false;
        Assert.True(_menu.IsEffectivelyEnabled);
    }

    [Fact]
    public void F10StillOpensTheMenu()
    {
        _window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F10 });
        Assert.True(_menu.IsOpen);
        _menu.Close();
    }

    [Theory]
    [InlineData("PART_MinimizeButton")]
    [InlineData("PART_MaximizeButton")]
    [InlineData("PART_CloseButton")]
    public void CaptionButtonStylesReplaceTheGeneralButtonLook(string name)
    {
        Application.Current!.Styles.Add(WindowsTitleBar.CaptionButtonStyles());
        var button = new Button { Name = name };
        // Like the decoration template, which colors the close button itself.
        button.SetValue(Button.BackgroundProperty, Brushes.Red, BindingPriority.Template);
        _bar.Children.Add(button);
        Arrange(1100);
        Assert.Equal(46, button.Width);
        Assert.True(double.IsNaN(button.Height));
        Assert.Equal(default, button.BorderThickness);
        Assert.Equal(default, button.CornerRadius);
        Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(button.Background).Color);
        ((IPseudoClasses)button.Classes).Set(":pointerover", true);
        var hover = name == "PART_CloseButton" ? Color.Parse("#C42B1C")
            : Assert.IsAssignableFrom<ISolidColorBrush>(Application.Current.FindResource("SurfaceHover")).Color;
        Assert.Equal(hover, Assert.IsAssignableFrom<ISolidColorBrush>(button.Background).Color);
    }

    private double Top(Visual visual) => visual.TranslatePoint(default, _window)!.Value.Y;

    private void Arrange(double width)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            _window.Measure(new Size(width, 650)); _window.Arrange(new Rect(0, 0, width, 650));
            var content = (Control)_window.Content!;
            content.InvalidateMeasure(); content.Measure(new Size(width, 650));
            content.InvalidateArrange(); content.Arrange(new Rect(0, 0, width, 650));
            Dispatcher.UIThread.RunJobs();
        }
    }
}
