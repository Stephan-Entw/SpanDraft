using System.Globalization;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.ViewModels;

// Window shell state of one workspace: panel collapse, status bar. Not persisted.
public sealed partial class EditorViewModel
{
    // Column rules from docs/design/MAIN_WINDOW_SPEC.md §2 (W = window width, both panels open).
    /// <summary>Model panel: clamp(260, 0.183 W, 302).</summary>
    public const double ModelPanelFraction = 0.183;
    public const double ModelPanelMinimumWidth = 260;
    public const double ModelPanelMaximumWidth = 302;
    /// <summary>Results panel: clamp(282, 0.215 W, 340).</summary>
    public const double ResultsPanelFraction = 0.215;
    public const double ResultsPanelMinimumWidth = 282;
    public const double ResultsPanelMaximumWidth = 340;
    /// <summary>Tool rail column: 10 px left margin plus the 46 px rail.</summary>
    public const double RailColumnWidth = 56;
    /// <summary>The drawing area keeps at least this width; below it the results panel collapses.</summary>
    public const double MinimumDrawingWidth = 500;
    /// <summary>Edge strip of a collapsed panel.</summary>
    public const double CollapsedPanelWidth = 30;

    private bool _isModelPanelOpen = true;
    private bool _isResultsPanelOpen = true;
    private double _workspaceWidth;

    public bool IsModelPanelOpen
    {
        get => _isModelPanelOpen;
        set
        {
            if (Set(ref _isModelPanelOpen, value)) NotifyPanelLayout();
        }
    }

    /// <summary>The user's choice. The panel may still be hidden for the window size; see <see cref="IsResultsPanelVisible"/>.</summary>
    public bool IsResultsPanelOpen
    {
        get => _isResultsPanelOpen;
        set
        {
            if (Set(ref _isResultsPanelOpen, value)) NotifyPanelLayout();
        }
    }

    /// <summary>Width of the window's content area, reported by the view. Zero until the first layout.</summary>
    public double WorkspaceWidth
    {
        get => _workspaceWidth;
        set
        {
            if (Set(ref _workspaceWidth, value)) NotifyPanelLayout();
        }
    }

    /// <summary>Both panels open at this window width would leave the drawing area below its minimum.</summary>
    public bool IsNarrow => WorkspaceWidth > 0 && WorkspaceWidth - RailColumnWidth
        - OpenModelPanelWidth(WorkspaceWidth) - OpenResultsPanelWidth(WorkspaceWidth) < MinimumDrawingWidth;

    /// <summary>The results panel is collapsed while the window is narrow and the model panel is open. Not persisted.</summary>
    public bool IsResultsPanelVisible => _isResultsPanelOpen && !(IsNarrow && _isModelPanelOpen);

    public double ModelPanelColumnWidth => _isModelPanelOpen ? OpenModelPanelWidth(WorkspaceWidth) : CollapsedPanelWidth;
    public double ResultsPanelColumnWidth => IsResultsPanelVisible ? OpenResultsPanelWidth(WorkspaceWidth) : CollapsedPanelWidth;

    /// <summary>Open model panel width for a window width: 18.3 % of the window in whole pixels, clamped to 260–302 px.</summary>
    public static double OpenModelPanelWidth(double windowWidth) =>
        Math.Clamp(Math.Round(windowWidth * ModelPanelFraction), ModelPanelMinimumWidth, ModelPanelMaximumWidth);

    /// <summary>Open results panel width for a window width: 21.5 % of the window in whole pixels, clamped to 282–340 px.</summary>
    public static double OpenResultsPanelWidth(double windowWidth) =>
        Math.Clamp(Math.Round(windowWidth * ResultsPanelFraction), ResultsPanelMinimumWidth, ResultsPanelMaximumWidth);

    public ActionCommand ToggleModelPanelCommand { get; }
    public ActionCommand ToggleResultsPanelCommand { get; }

    /// <summary>Opening the model panel in a narrow window collapses the results panel, so that the two never overlap.</summary>
    private void ToggleModelPanel()
    {
        if (IsModelPanelOpen)
        {
            IsModelPanelOpen = false;
            return;
        }
        IsModelPanelOpen = true;
        if (IsNarrow) IsResultsPanelOpen = false;
    }

    /// <summary>Opening the results panel in a narrow window collapses the model panel, so that the two never overlap.</summary>
    private void ToggleResultsPanel()
    {
        if (IsResultsPanelVisible)
        {
            IsResultsPanelOpen = false;
            return;
        }
        IsResultsPanelOpen = true;
        if (IsNarrow) IsModelPanelOpen = false;
    }

    private void NotifyPanelLayout()
    {
        Notify(nameof(ModelPanelColumnWidth));
        Notify(nameof(ResultsPanelColumnWidth));
        Notify(nameof(IsNarrow));
        Notify(nameof(IsResultsPanelVisible));
    }

    /// <summary>Status bar, left: the calculation status of the current model.</summary>
    public string CalculationStatusText => Presentation.StatusTitle;

    /// <summary>Status bar, right: object counts of the model (supports, loads, hinges).</summary>
    public string ObjectCountsText => string.Format(CultureInfo.CurrentCulture, Strings.StatusObjectCounts,
        Overview.Supports.Count, Overview.Forces.Count + Overview.Moments.Count + Overview.DistributedLoads.Count,
        Overview.MomentReleases.Count);

    /// <summary>Status bar, right: the name of the active unit profile.</summary>
    public string UnitProfileText => ResultPresentation.Profile.Kind switch
    {
        UnitProfileKind.MechanicalEngineering => Strings.ProfileMechanical,
        UnitProfileKind.StructuralEngineering => Strings.ProfileStructural,
        UnitProfileKind.UnitedStates => Strings.ProfileUnitedStates,
        _ => Strings.ProfileCustom
    };

    private void NotifyStatusBar()
    {
        Notify(nameof(CalculationStatusText));
        Notify(nameof(ObjectCountsText));
        Notify(nameof(UnitProfileText));
    }
}
