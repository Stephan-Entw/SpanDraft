using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>Local setup text buffer; only confirmation changes the recoverable draft.</summary>
public sealed class ProjectInfoInput : ObservableObject
{
    private readonly ProjectSetupViewModel? _owner;
    private string _text;
    private bool _hasError;
    public ProjectInfoInput(ProjectSetupViewModel? owner, string? value, string? requiredMessage = null)
    {
        _owner = owner; ErrorText = requiredMessage;
        ConfirmedValue = ProjectInfo.Optional(value); _text = ConfirmedValue ?? "";
    }
    public string? ConfirmedValue { get; private set; }
    public bool IsEditing { get; private set; }
    public string Text
    {
        get => _text;
        set
        {
            if (_owner?.IsBusy == true || !Set(ref _text, value)) return;
            IsEditing = true; HasError = false;
            _owner?.RefreshInfo();
        }
    }
    public bool HasError { get => _hasError; private set => Set(ref _hasError, value); }
    public string? ErrorText { get; }
    public void Begin() { if (_owner?.IsBusy != true) IsEditing = true; }
    public bool Confirm()
    {
        if (_owner?.IsBusy == true) return false;
        var value = ProjectInfo.Optional(Text);
        bool changed = value != ConfirmedValue;
        ConfirmedValue = value; HasError = false;
        Text = value ?? ""; IsEditing = false;
        if (changed) _owner?.InfoCommitted();
        return true;
    }
    public void Cancel()
    {
        if (_owner?.IsBusy == true) return;
        HasError = false; Text = ConfirmedValue ?? ""; IsEditing = false;
    }
    public void LoseFocus()
    {
        if (_owner?.IsBusy == true || _owner?.Libraries?.PreserveSetupInputs == true || !IsEditing) return;
        Confirm();
    }
}

public sealed class ProjectInfoEditor(ProjectInfo? original, string? suggestion = null)
{
    public ProjectInfoInput CalculationTitleInput { get; } = new(null, original?.CalculationTitle);
    public ProjectInfoInput AuthorInput { get; } = new(null, original?.Author ?? suggestion);
    public ProjectInfoInput ProjectTitleInput { get; } = new(null, original?.ProjectTitle);
    public ProjectInfoInput ReferenceInput { get; } = new(null, original?.Reference);
    public ProjectInfo? Value => ProjectInfo.Normalize(new(CalculationTitleInput.Text, ProjectTitleInput.Text,
        ReferenceInput.Text, AuthorInput.Text));
}
