using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.Platforms.Windows;

/// <summary>
/// The one-row title bar of a workspace window: application icon, the window's own <see cref="Menu"/> and the centered
/// document name. The caption buttons are the window decorations' own and are drawn over its right end.
/// </summary>
internal sealed class WindowsTitleBar : Panel
{
    internal const double BarHeight = 38;
    // Three caption buttons; the document name keeps clear of them.
    internal const double CaptionButtonsWidth = 138;
    private const double Gap = 12;

    private readonly Border _background = new() { BorderThickness = new(0, 0, 0, 1) };
    private readonly StackPanel _leading = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };

    internal TextBlock DocumentName { get; } = new()
    {
        FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    private WindowsTitleBar(Menu menu)
    {
        Height = BarHeight;
        VerticalAlignment = VerticalAlignment.Top;
        WindowDecorationProperties.SetElementRole(this, WindowDecorationsElementRole.TitleBar);
        // The menu takes pointer input itself; everywhere else the bar drags the window.
        WindowDecorationProperties.SetElementRole(menu, WindowDecorationsElementRole.User);
        using (var stream = AssetLoader.Open(new("avares://SpanDraft.Desktop/Assets/AppIcon/app-icon-1024.png")))
        {
            var icon = new Image
            {
                Width = 16, Height = 16, Margin = new(12, 0, 8, 0),
                Source = Bitmap.DecodeToWidth(stream, 64, BitmapInterpolationMode.HighQuality)
            };
            RenderOptions.SetBitmapInterpolationMode(icon, BitmapInterpolationMode.HighQuality);
            _leading.Children.Add(icon);
        }
        _leading.Children.Add(menu);
        _background[!Border.BackgroundProperty] = new DynamicResourceExtension("SurfaceSubtle");
        _background[!Border.BorderBrushProperty] = new DynamicResourceExtension("Border");
        Children.Add(_background);
        Children.Add(_leading);
        Children.Add(DocumentName);
    }

    public static IStyle CaptionButtonStyles()
    {
        var source = new Uri("avares://SpanDraft.Desktop/Platforms/Windows/CaptionButtons.axaml");
        return new StyleInclude(source) { Source = source };
    }

    /// <summary>Moves the menu into the title bar; the content and the editor overlay, if there is one, start below it.</summary>
    public static WindowsTitleBar Attach(Window window, Menu menu, Control? overlay)
    {
        var root = (Panel)window.Content!;
        var body = (Control)root.Children[0];
        ((Panel)menu.Parent!).Children.Remove(menu);

        // Local values replace the look of the menu row without touching the menu's definition.
        menu.Height = BarHeight - 1;
        menu.Background = Brushes.Transparent;
        menu.BorderThickness = default;
        menu.Styles.Add(new Style(x => x.OfType<Menu>().Child().OfType<MenuItem>())
        {
            Setters =
            {
                new Setter(MenuItem.PaddingProperty, new Thickness(9, 5)),
                new Setter(MenuItem.FontSizeProperty, 13d),
                new Setter(Layoutable.VerticalAlignmentProperty, VerticalAlignment.Center)
            }
        });

        var bar = new WindowsTitleBar(menu);
        body.Margin = new(0, BarHeight, 0, 0);
        if (overlay is not null) overlay.Margin = body.Margin;
        root.Children.Add(bar);
        window.ExtendClientAreaToDecorationsHint = true;
        window.ExtendClientAreaTitleBarHeightHint = BarHeight;

        // The overlay blocks the menu only; the window stays movable.
        if (overlay is not null) overlay.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) menu.IsEnabled = !overlay.IsVisible; };
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.TitleProperty) bar.ShowTitle(window.Title);
            else if (e.Property == WindowBase.IsActiveProperty) bar.ShowActivity(window);
        };
        bar.ShowTitle(window.Title);
        // The window decorations exist only once the window is shown.
        window.Opened += (_, _) => bar.ShowActivity(window);
        bar.ShowActivity(window);
        return bar;
    }

    // The window title names the application for the task bar; the bar already shows its icon.
    private void ShowTitle(string? title)
    {
        string suffix = " — " + Strings.ApplicationTitle;
        DocumentName.Text = title?.EndsWith(suffix, StringComparison.Ordinal) == true ? title[..^suffix.Length] : title;
        InvalidateMeasure();
    }

    private void ShowActivity(Window window)
    {
        DocumentName[!TextBlock.ForegroundProperty] =
            new DynamicResourceExtension(window.IsActive ? "TextPrimary" : "TextDisabled");
        // The caption buttons belong to the window decorations, which sit above the window in the visual tree.
        var root = window.GetVisualAncestors().LastOrDefault() ?? window;
        foreach (var button in root.GetVisualDescendants().OfType<Button>())
            if (button.Name is "PART_MinimizeButton" or "PART_MaximizeButton" or "PART_CloseButton")
                button.Classes.Set("inactive", !window.IsActive);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _background.Measure(availableSize);
        _leading.Measure(new Size(double.PositiveInfinity, BarHeight));
        DocumentName.Measure(new Size(NameWidth(availableSize.Width), BarHeight));
        return new Size(0, BarHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _background.Arrange(new Rect(finalSize));
        _leading.Arrange(new Rect(0, 0, _leading.DesiredSize.Width, finalSize.Height - 1));
        double width = Math.Min(DocumentName.DesiredSize.Width, NameWidth(finalSize.Width));
        DocumentName.Arrange(new Rect(Math.Round((finalSize.Width - width) / 2), 0, width, finalSize.Height - 1));
        return finalSize;
    }

    // Centered in the window, so both sides reserve the wider of the menu and the caption buttons.
    private double NameWidth(double barWidth) =>
        Math.Max(0, barWidth - 2 * (Math.Max(_leading.DesiredSize.Width, CaptionButtonsWidth) + Gap));
}
