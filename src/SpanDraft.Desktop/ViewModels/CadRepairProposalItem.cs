using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>One connection repair of the preparation. The user can locate it in the drawing and exclude it.</summary>
public sealed class CadRepairProposalItem(int index, CadConnectionProposal proposal, bool included, string label,
    Action<CadRepairProposalItem> changed) : ObservableObject
{
    private bool _included = included;
    public int Index { get; } = index;
    public CadConnectionProposal Proposal { get; } = proposal;
    public string Label { get; } = label;

    public bool IsIncluded
    {
        get => _included;
        set { if (Set(ref _included, value)) changed(this); }
    }

    internal void SetIncludedSilently(bool value) => Set(ref _included, value, nameof(IsIncluded));
}
