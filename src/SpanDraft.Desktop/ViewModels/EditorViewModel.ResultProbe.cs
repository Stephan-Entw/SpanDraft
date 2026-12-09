using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Controls;
using SpanDraft.Solver;

namespace SpanDraft.Desktop.ViewModels;

public sealed record ResultProbeRow(string Label, string Value);

public sealed partial class EditorViewModel
{
    private bool _isResultProbeTool, _isResultProbeFixed, _probeAtStation;
    private Length? _resultProbePosition;
    private IReadOnlyList<ResultProbeRow> _resultProbeRows = [];

    public ActionCommand ResultProbeToolCommand { get; }
    public bool CanResultProbe => Presentation.IsSuccess && !IsBusy;
    public bool IsResultProbeTool => _isResultProbeTool;
    public bool IsResultProbeFixed => _isResultProbeFixed;
    public Length? ResultProbePosition => _resultProbePosition;
    public IReadOnlyList<ResultProbeRow> ResultProbeRows => _resultProbeRows;

    public void ToggleResultProbeTool()
    {
        if (!CanResultProbe) return;
        bool deactivate = IsResultProbeTool;
        CancelEditorInteraction();
        if (deactivate) return;
        _isResultProbeTool = true;
        Notify(nameof(IsResultProbeTool));
        Notify(nameof(IsEditorNeutral));
    }

    public void HoverResultProbe(Length? position, bool atStation = false)
    {
        if (!IsResultProbeTool || IsResultProbeFixed || !CanResultProbe) return;
        SetResultProbe(position, atStation);
    }

    public void ToggleResultProbeFixed(Length position, bool atStation = false)
    {
        if (!IsResultProbeTool || !CanResultProbe || position.Meters > Document.Length.Meters) return;
        SetResultProbe(position, atStation);
        _isResultProbeFixed = !_isResultProbeFixed;
        Notify(nameof(IsResultProbeFixed));
    }

    public void CancelResultProbe()
    {
        if (Session.IsFrozen) return;
        if (!IsResultProbeTool) return;
        _isResultProbeTool = _isResultProbeFixed = _probeAtStation = false;
        _resultProbePosition = null;
        RefreshResultProbe();
        Notify(nameof(ResultProbePosition));
        Notify(nameof(IsResultProbeFixed));
        Notify(nameof(IsResultProbeTool));
        Notify(nameof(IsEditorNeutral));
    }

    private void SetResultProbe(Length? position, bool atStation)
    {
        if (position is { } p && p.Meters > Document.Length.Meters) position = null;
        if (_resultProbePosition == position && _probeAtStation == atStation) return;
        _resultProbePosition = position;
        _probeAtStation = atStation;
        RefreshResultProbe();
        Notify(nameof(ResultProbePosition));
    }

    private void RefreshResultProbe()
    {
        var rows = new List<ResultProbeRow>();
        if (ResultProbePosition is { } position && Presentation.Result is { } result)
        {
            var unit = ResultPresentation.Profile[QuantityKind.BeamLength];
            rows.Add(new("x", QuantityFormatter.FormatInput(position.Meters, unit, ResultPresentation)));
            var solution = result.Solution;
            bool end = position == Document.Length;
            var primary = solution.EvaluateAt(position, end ? EvaluationSide.Left : EvaluationSide.Right);
            var left = _probeAtStation && position.Meters > 0 && !end
                ? solution.EvaluateAt(position, EvaluationSide.Left) : primary;
            bool installed = primary.DisplacementY is not null;
            switch (ResultPlane)
            {
                case ResultPlane.Xz:
                    Add(installed ? "wz" : "w", QuantityKind.TransverseDisplacement, left.TransverseDisplacement.Meters, primary.TransverseDisplacement.Meters);
                    Add(installed ? "ψz" : "θ", QuantityKind.Rotation, left.RotationRadians, primary.RotationRadians);
                    Add(installed ? "Vz" : "V", QuantityKind.TransverseForce, left.ShearForce.Newtons, primary.ShearForce.Newtons);
                    Add(installed ? "My" : "M", QuantityKind.Moment, left.BendingMoment.NewtonMeters, primary.BendingMoment.NewtonMeters);
                    break;
                case ResultPlane.Xy:
                    Add("wy", QuantityKind.TransverseDisplacement, left.DisplacementY!.Value.Meters, primary.DisplacementY!.Value.Meters);
                    Add("ψy", QuantityKind.Rotation, left.SlopeY!.Value, primary.SlopeY!.Value);
                    Add("Vy", QuantityKind.TransverseForce, left.ShearForceY!.Value.Newtons, primary.ShearForceY!.Value.Newtons);
                    Add("Mz", QuantityKind.Moment, left.BendingMomentZ!.Value.NewtonMeters, primary.BendingMomentZ!.Value.NewtonMeters);
                    break;
                case ResultPlane.Resultant:
                    Add("|w|", QuantityKind.TransverseDisplacement, ResultantValue(left, ResultDiagramKind.TransverseDisplacement), ResultantValue(primary, ResultDiagramKind.TransverseDisplacement));
                    Add("|V|", QuantityKind.TransverseForce, ResultantValue(left, ResultDiagramKind.ShearForce), ResultantValue(primary, ResultDiagramKind.ShearForce));
                    Add("|M|", QuantityKind.Moment, ResultantValue(left, ResultDiagramKind.BendingMoment), ResultantValue(primary, ResultDiagramKind.BendingMoment));
                    break;
            }
        }
        _resultProbeRows = rows;
        Notify(nameof(ResultProbeRows));

        void Add(string label, QuantityKind kind, double left, double right)
        {
            string a = QuantityFormatter.FormatResult(left, kind, ResultPresentation);
            string b = QuantityFormatter.FormatResult(right, kind, ResultPresentation);
            if (a == b) rows.Add(new(label, b));
            else { rows.Add(new(label + "−", a)); rows.Add(new(label + "+", b)); }
        }
    }

    internal static double ResultantValue(BeamSectionResult result, ResultDiagramKind kind) => kind switch
    {
        ResultDiagramKind.TransverseDisplacement => double.Hypot(result.DisplacementY!.Value.Meters, result.TransverseDisplacement.Meters),
        ResultDiagramKind.ShearForce => double.Hypot(result.ShearForceY!.Value.Newtons, result.ShearForce.Newtons),
        ResultDiagramKind.BendingMoment => double.Hypot(result.BendingMomentZ!.Value.NewtonMeters, result.BendingMoment.NewtonMeters),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private void RefreshResultProbeAvailability()
    {
        Notify(nameof(CanResultProbe));
        ResultProbeToolCommand.Refresh();
    }
}
