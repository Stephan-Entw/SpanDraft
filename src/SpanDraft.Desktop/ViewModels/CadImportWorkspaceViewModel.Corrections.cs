using System.Collections.Immutable;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>A connection that the preparation has corrected without a question.</summary>
/// <param name="At">Where both elements end now, in the coordinates of the drawing.</param>
/// <param name="Meters">The way of the end that was moved farther, in the real size of the section.</param>
internal sealed record CadCorrection(PlacedPoint At, CadConnectionKind Kind, double Meters);

/// <summary>
/// What the preparation has corrected by itself, for the panel and the marks in the drawing. It only shows what a result already
/// contains: nothing here is an input of the calculation, a change of the selection, or a step of the history.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    private ImmutableArray<CadCorrection> corrections = [];
    private bool _showsCorrections, _showsHoles;

    public int CorrectionCount => corrections.Length;
    public bool HasCorrections => !corrections.IsEmpty;

    /// <summary>Whether the drawing marks the corrected places. The choice of the user holds until another file is opened.</summary>
    public bool ShowsCorrections { get => _showsCorrections; set { if (Set(ref _showsCorrections, value)) { Notify(nameof(CorrectionMarks)); Notify(nameof(CorrectionsTip)); } } }
    public string CorrectionsTip => _showsCorrections ? Strings.CadImportHideCorrections : Strings.CadImportShowCorrections;

    /// <summary>What the drawing marks.</summary>
    internal IReadOnlyList<CadCorrection> CorrectionMarks => _showsCorrections ? corrections : [];

    /// <summary>The number of holes is only known for a finished section.</summary>
    public bool ShowsHoles { get => _showsHoles; private set => Set(ref _showsHoles, value); }

    // Decisions of the user are no automatic corrections, and an end that did not have to move was not corrected.
    private void ShowCorrections() => SetCorrections(candidate is null ? [] : [.. candidate.AppliedConnections
        .Where(repair => repair.DisplacementBoundMeters > 0 && Decided(gapDecisions, repair.First, repair.Second) != true)
        .Select(repair => new CadCorrection(InDrawing(repair.Joint), repair.Kind, repair.DisplacementBoundMeters))]);

    private void SetCorrections(ImmutableArray<CadCorrection> found)
    {
        if (found.IsEmpty && corrections.IsEmpty) return;
        corrections = found;
        Notify(nameof(CorrectionCount)); Notify(nameof(HasCorrections)); Notify(nameof(CorrectionMarks));
    }

    // While a click is calculated in silence, the rows below each other stay where they are.
    private void ShowHoles() { if (!choosing && !silent) ShowsHoles = CanApply; }

    /// <summary>What was done at one mark, which can stand for several places that lie too close together to be told apart.</summary>
    internal static (string What, string Way) Describe(IReadOnlyCollection<CadCorrection> marked)
    {
        var kinds = marked.Select(correction => correction.Kind).Distinct().ToArray();
        string what = kinds is not [var kind] ? Strings.CadImportCorrectionMixed
            : kind == CadConnectionKind.Extension ? Strings.CadImportCorrectionExtension : Strings.CadImportCorrectionApproximation;
        string way = Deviation(marked.Max(correction => correction.Meters));
        return marked.Count == 1 ? (what, Format(Strings.CadImportCorrectionWay, way))
            : (Format(Strings.CadImportCorrectionSeveral, marked.Count, what), Format(Strings.CadImportCorrectionLargest, way));
    }
}
