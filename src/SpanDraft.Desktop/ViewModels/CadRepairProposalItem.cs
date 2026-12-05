using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>One proposed connection repair and whether the user includes it in the approval.</summary>
public sealed class CadRepairProposalItem(int index, CadConnectionProposal proposal, string label, Action<CadRepairProposalItem> changed) : ObservableObject
{
    private bool _included = true;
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
