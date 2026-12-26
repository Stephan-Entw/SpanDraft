using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.Platforms.MacOS;

/// <summary>
/// The system menu bar of one window, mirrored from its in-window <see cref="Menu"/>, which stays the only definition of
/// headers, commands, states and gestures.
/// </summary>
internal sealed class MacMenu
{
    internal sealed record Host(
        Func<bool> IsBlocked,
        Action<bool> SetMenuOpen,
        Func<TextBox?> EditableTextFocus,
        Func<IReadOnlyList<(string Title, bool IsCurrent, Action Activate)>> Windows);

    private readonly Host _host;
    private readonly List<(MenuItem Source, NativeMenuItem Target)> _items = [];
    private readonly List<(Separator Source, NativeMenuItemSeparator Target)> _separators = [];
    private readonly MenuItem _undo, _redo;

    private MacMenu(Host host, MenuItem undo, MenuItem redo) => (_host, _undo, _redo) = (host, undo, redo);

    public NativeMenu Root { get; } = new();

    /// <param name="applicationItems">Entries that live in the application menu and are therefore left out here.</param>
    public static MacMenu Attach(Window window, Menu source, MenuItem undo, MenuItem redo,
        IReadOnlyCollection<MenuItem> applicationItems, Host host)
    {
        var menu = new MacMenu(host, undo, redo);
        var topLevel = source.Items.OfType<MenuItem>().ToList();
        foreach (var top in topLevel)
        {
            // The window menu precedes Help, as on every Mac application.
            if (ReferenceEquals(top, topLevel[^1])) menu.Root.Add(menu.WindowMenu(window));
            menu.Root.Add(menu.Mirror(top, applicationItems));
        }
        NativeMenu.SetMenu(window, menu.Root);
        menu.Refresh();
        return menu;
    }

    /// <summary>Re-reads every state; the system asks for it before a menu opens or a key equivalent is matched.</summary>
    public void Refresh()
    {
        bool blocked = _host.IsBlocked();
        foreach (var (source, target) in _items)
        {
            target.Header = source.Header as string;
            target.IsVisible = source.IsVisible;
            target.Gesture = source.InputGesture;
            if (source.ToggleType != MenuItemToggleType.None) target.IsChecked = source.IsChecked;
            target.IsEnabled = target.Menu is not null || !blocked && IsEnabled(source);
        }
        foreach (var (source, target) in _separators) target.IsVisible = source.IsVisible;
    }

    private static bool IsEnabled(MenuItem source) =>
        source.IsEnabled && (source.Command?.CanExecute(source.CommandParameter) ?? true);

    private NativeMenuItemBase Mirror(MenuItem source, IReadOnlyCollection<MenuItem> excluded)
    {
        var target = new NativeMenuItem { ToggleType = source.ToggleType };
        _items.Add((source, target));
        Observe(source);
        if (source.Items.Count == 0)
        {
            target.Click += (_, _) => Invoke(source);
            return target;
        }

        var submenu = Submenu();
        Separator? separator = null;
        foreach (var item in source.Items)
        {
            if (item is Separator line) separator = submenu.Items.Count > 0 ? line : null;
            else if (item is MenuItem child && !excluded.Contains(child))
            {
                if (separator is not null)
                {
                    var native = new NativeMenuItemSeparator();
                    _separators.Add((separator, native));
                    separator.PropertyChanged += (_, e) => { if (e.Property == Visual.IsVisibleProperty) Refresh(); };
                    submenu.Add(native);
                }
                separator = null;
                submenu.Add(Mirror(child, excluded));
            }
        }
        target.Menu = submenu;
        return target;
    }

    private NativeMenu Submenu()
    {
        var submenu = new NativeMenu();
        submenu.NeedsUpdate += (_, _) => Refresh();
        submenu.Opening += (_, _) => _host.SetMenuOpen(true);
        // The system closes a menu before it reports the click.
        submenu.Closed += (_, _) => Dispatcher.UIThread.Post(() => _host.SetMenuOpen(false));
        return submenu;
    }

    private void Observe(MenuItem source)
    {
        EventHandler changed = (_, _) => Dispatcher.UIThread.Post(Refresh);
        var command = source.Command;
        if (command is not null) command.CanExecuteChanged += changed;
        source.PropertyChanged += (_, e) =>
        {
            if (e.Property == MenuItem.CommandProperty)
            {
                if (command is not null) command.CanExecuteChanged -= changed;
                command = e.GetNewValue<ICommand?>();
                if (command is not null) command.CanExecuteChanged += changed;
            }
            else if (e.Property != MenuItem.HeaderProperty && e.Property != Visual.IsVisibleProperty
                && e.Property != InputElement.IsEnabledProperty && e.Property != MenuItem.IsCheckedProperty
                && e.Property != MenuItem.InputGestureProperty) return;
            Refresh();
        };
    }

    private void Invoke(MenuItem source)
    {
        // A state can have changed since the menu was last updated.
        if (_host.IsBlocked() || !IsEnabled(source)) return;
        // The system consumes the key equivalent, so a focused input gets its own undo from here.
        if ((source == _undo || source == _redo) && _host.EditableTextFocus() is { } input)
        {
            if (source == _undo) input.Undo(); else input.Redo();
            return;
        }
        _host.SetMenuOpen(true);
        try
        {
            if (source.Command is { } command) command.Execute(source.CommandParameter);
            else source.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        finally { Dispatcher.UIThread.Post(() => _host.SetMenuOpen(false)); }
    }

    private NativeMenuItem WindowMenu(Window window)
    {
        var minimize = new NativeMenuItem(Strings.Minimize) { Gesture = new KeyGesture(Key.M, KeyModifiers.Meta) };
        minimize.Click += (_, _) => window.WindowState = WindowState.Minimized;
        var zoom = new NativeMenuItem(Strings.MenuZoom);
        zoom.Click += (_, _) => window.WindowState =
            window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        var submenu = new NativeMenu { minimize, zoom };
        void ListWindows()
        {
            while (submenu.Items.Count > 2) submenu.Items.RemoveAt(2);
            var windows = _host.Windows();
            if (windows.Count == 0) return;
            submenu.Add(new NativeMenuItemSeparator());
            foreach (var (title, isCurrent, activate) in windows)
            {
                var entry = new NativeMenuItem(title) { ToggleType = MenuItemToggleType.CheckBox, IsChecked = isCurrent };
                entry.Click += (_, _) => activate();
                submenu.Add(entry);
            }
        }
        submenu.NeedsUpdate += (_, _) => ListWindows();
        ListWindows();
        return new NativeMenuItem(Strings.MenuWindow) { Menu = submenu };
    }
}
