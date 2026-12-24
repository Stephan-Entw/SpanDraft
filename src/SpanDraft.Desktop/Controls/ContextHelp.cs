using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.Controls;

/// <summary>Associates an Avalonia input element with an offline manual topic.</summary>
public sealed class ContextHelp : AvaloniaObject
{
    public static readonly AttachedProperty<string?> TopicProperty =
        AvaloniaProperty.RegisterAttached<ContextHelp, Control, string?>("Topic");

    static ContextHelp() => TopicProperty.Changed.AddClassHandler<Control>((control, _) => UpdateToolTip(control));

    public static string? GetTopic(Control control) => control.GetValue(TopicProperty);
    public static void SetTopic(Control control, string? value) => control.SetValue(TopicProperty, value);

    private static void UpdateToolTip(Control control)
    {
        var strings = GetTopic(control) switch
        {
            "tool-fixed" => (Strings.FixedSupport, Strings.HelpFixed),
            "tool-pinned" => (Strings.PinnedSupport, Strings.HelpPinned),
            "tool-roller" => (Strings.RollerSupport, Strings.HelpRoller),
            "tool-translational-spring" => (Strings.TranslationalSpringSupport, Strings.HelpTranslationalSpring),
            "tool-rotational-spring" => (Strings.RotationalSpringSupport, Strings.HelpRotationalSpring),
            "tool-hinge" => (Strings.MomentRelease, Strings.HelpHinge),
            "spring-stiffness" => (Strings.SpringTranslationalName, Strings.HelpSpringStiffness),
            "rotation-stiffness" when control is CheckBox => (Strings.SpringRigidTranslationLabel, Strings.HelpRigidTranslation),
            "rotation-stiffness" => (Strings.SpringRotationalName, Strings.HelpRotationStiffness),
            "tool-point-force" => (Strings.PointForce, Strings.HelpPointForce),
            "safety-factor" => (Strings.SafetyFactorLabel, Strings.HelpSafetyFactor),
            "force-sign" => (Strings.PointForce, Strings.HelpForceSign),
            "status-missing-supports" => (Strings.NoResultsYet, Strings.HelpMissingSupports),
            "tool-moment" => (Strings.Moment, Strings.HelpMoment),
            "moment-sign" => (Strings.MomentValueLabel, Strings.HelpMomentSign),
            "tool-distributed-load" => (Strings.DistributedLoad, Strings.HelpDistributedLoad),
            "distributed-load-values" => (Strings.DistributedLoad, Strings.HelpDistributedLoadValues),
            "tool-self-weight" => (Strings.SelfWeight, Strings.HelpSelfWeight),
            "tool-result-probe" => (Strings.ResultProbe, Strings.HelpResultProbe),
            "result-plane" => (Strings.ResultPlane, Strings.HelpResultPlane),
            "installation-angle" => (Strings.SegmentOrientation, Strings.HelpInstallationAngle),
            "position-reference" => (Strings.PositionReference, Strings.HelpPositionReference),
            "action-create-report" => (Strings.CreateReport, Strings.HelpCreateReport),
            "report-object-notes" => (Strings.ReportIncludeObjectNotes, Strings.HelpReportObjectNotes),
            _ => default
        };
        if (strings.Item1 is null)
        {
            control.ClearValue(ToolTip.TipProperty);
            control.ClearValue(AutomationProperties.HelpTextProperty);
            return;
        }

        var tip = Describe(strings.Item1, strings.Item2);
        tip.Children.Add(new TextBlock { Text = Strings.HelpPressF1, Opacity = 0.75 });
        ToolTip.SetTip(control, tip);
        AutomationProperties.SetHelpText(control, strings.Item2 + " " + Strings.HelpPressF1);
    }

    /// <summary>Tooltip content of a tool: its name and a short explanation.</summary>
    internal static StackPanel Describe(string? name, string text) => new()
    {
        MaxWidth = 270, Spacing = 4,
        Children =
        {
            new TextBlock { Text = name, FontWeight = FontWeight.SemiBold },
            new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }
        }
    };

    internal static void Attach(Window window, Func<Control?>? activeFlyout = null,
        Func<string?, Task>? openHelp = null, Func<bool>? canOpen = null)
    {
        Point? pointer = null;
        bool preferPointer = false;
        void TrackPointer(object? sender, PointerEventArgs e)
        {
            pointer = e.GetPosition(window);
            preferPointer = true;
        }
        window.AddHandler(InputElement.PointerMovedEvent, TrackPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.PointerPressedEvent, TrackPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.PointerExited += (_, _) => pointer = null;
        window.Deactivated += (_, _) => pointer = null;
        window.AddHandler(InputElement.KeyDownEvent, async (_, e) =>
        {
            if (e.Key != Key.F1 || e.KeyModifiers != KeyModifiers.None)
            {
                preferPointer = false;
                return;
            }
            if (!window.IsEffectivelyEnabled || canOpen?.Invoke() == false) return;
            e.Handled = true;
            var scope = activeFlyout?.Invoke() ?? window;
            var hovered = pointer is { } point ? window.InputHitTest(point, enabledElementsOnly: false) as Visual : null;
            var focused = window.FocusManager?.GetFocusedElement() as Visual;
            string? topic = Resolve(scope, focused, hovered, preferPointer);
            if (openHelp is not null) await openHelp(topic);
            else await new UserManualLauncher(window.Launcher.LaunchUriAsync).OpenAsync(topic);
        }, RoutingStrategies.Tunnel);
    }

    internal static string? Resolve(Control scope, Visual? focused, Visual? hovered, bool preferPointer) =>
        preferPointer ? TopicWithin(scope, hovered) ?? TopicWithin(scope, focused)
            : TopicWithin(scope, focused) ?? TopicWithin(scope, hovered);

    private static string? TopicWithin(Control scope, Visual? element)
    {
        string? topic = null;
        for (var current = element; current is not null && current.IsVisible; current = current.GetVisualParent())
        {
            if (current is Control control) topic ??= GetTopic(control);
            if (ReferenceEquals(scope, current)) return topic;
        }
        return null;
    }
}
