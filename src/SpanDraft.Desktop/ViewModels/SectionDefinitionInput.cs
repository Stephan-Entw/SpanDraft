using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>Typing is transient. Only Commit can change the confirmed SI value.</summary>
public sealed class SectionDefinitionInput : ObservableObject
{
    /// <summary>
    /// What history keeps of one field. Typed and rejected texts are kept verbatim; a valid confirmed value only as SI, so
    /// that it is never parsed back from its formatted text.
    /// </summary>
    internal sealed record Snapshot(double? ConfirmedValue, bool HasInteracted, string? PendingText, string? InvalidText);
    internal event Action? BeforeCommittedValueChange;
    private readonly Action<SectionDefinitionInput, bool> _changed;
    private readonly bool _nonnegative;
    private readonly Func<bool>? _isBusy;
    private string Format(double value) => InputQuantityFormatter.FormatExact(value, Unit);
    private string ParseMessage => _nonnegative ? Strings.NonnegativeInput : Strings.PositiveInput;
    private string _pendingText = "", _committedText = "";
    private string? _error;
    private bool _parseError;
    private bool _revealed;
    public SectionDefinitionInput(string key, UnitDefinition unit, Action<SectionDefinitionInput, bool> changed, bool nonnegative = false, TechnicalText? displayLabel = null, Func<bool>? isBusy = null)
    { Key = key; Unit = unit; _changed = changed; _nonnegative = nonnegative; _isBusy = isBusy; DisplayText = displayLabel ?? TechnicalSymbols.SectionInput(key); }
    public string Key { get; }
    public UnitDefinition Unit { get; }
    public string Symbol => TechnicalSymbols.SectionInput(Key).PlainText;
    public TechnicalText DisplayText { get; }
    public string DisplayLabel => DisplayText.PlainText;
    public bool HasRadiusHint => Key == "r";
    public bool LastCommitChangedValue { get; private set; }
    public string Label => DisplayLabel + " [" + Unit.Symbol + "]";
    public string PendingText
    {
        get => _pendingText;
        set
        {
            if (_isBusy?.Invoke() != true && Set(ref _pendingText, value))
            {
                Notify(nameof(IsPending));
                RefreshParseError();
                _changed(this, false);
            }
        }
    }
    public double? ConfirmedValue { get; private set; }
    public bool IsPending => PendingText != _committedText;
    // A shown parse error stays while the text is unreadable and disappears the moment it becomes valid. The rejected
    // text typed again is the confirmed state again, and so is its error.
    private void RefreshParseError()
    {
        if (_parseError && !IsPending) SetError(ParseMessage);
        else if (_error == ParseMessage && TryParsePendingValue(out _)) SetError(null);
    }
    public bool HasInteracted { get; private set; }
    public bool HasParseError => _parseError;
    public string? Error => _error;
    public bool HasError => Error is not null;
    internal bool TryParsePendingValue(out double value) => InputQuantityFormatter.TryParse(PendingText, Unit, out value)
        && (_nonnegative ? value >= 0 : value > 0);
    /// <param name="committedOnly">Leaves the typed text out: the state the field returns to when its commit is undone.</param>
    internal Snapshot Capture(bool committedOnly = false) => new(ConfirmedValue, HasInteracted,
        !committedOnly && IsPending ? PendingText : null, _parseError ? _committedText : null);
    internal void Restore(Snapshot snapshot)
    {
        ConfirmedValue = snapshot.ConfirmedValue;
        HasInteracted = snapshot.HasInteracted;
        _parseError = snapshot.InvalidText is not null;
        _committedText = snapshot.InvalidText ?? (ConfirmedValue is { } value ? Format(value) : "");
        _pendingText = snapshot.PendingText ?? _committedText;
        LastCommitChangedValue = false;
        SetError(null);
        RefreshParseError();
        Notify(nameof(PendingText)); Notify(nameof(ConfirmedValue)); Notify(nameof(IsPending)); Notify(nameof(HasInteracted));
    }
    /// <summary>Puts typed, unconfirmed text back after a history step restored the confirmed values.</summary>
    internal void RestorePendingText(string text)
    {
        if (text == _pendingText) return;
        _pendingText = text;
        RefreshParseError();
        Notify(nameof(PendingText)); Notify(nameof(IsPending));
    }
    // Loading a preset keeps the original SI value; display-unit round trips must not alter it.
    internal void Load(double value)
    {
        LastCommitChangedValue = ConfirmedValue != value;
        ConfirmedValue = value;
        _pendingText = _committedText = Format(value);
        _parseError = false;
        HasInteracted = true;
        SetError(null);
        Notify(nameof(PendingText)); Notify(nameof(ConfirmedValue)); Notify(nameof(IsPending));
    }
    public bool Commit()
    {
        if (_isBusy?.Invoke() == true) return false;
        if (HasInteracted && !IsPending) return !HasError;
        LastCommitChangedValue = false;
        var previousValue = ConfirmedValue;
        bool invalid = !TryParsePendingValue(out var value);
        if (!invalid && ConfirmedValue != value) BeforeCommittedValueChange?.Invoke();
        HasInteracted = true;
        _committedText = PendingText;
        _parseError = invalid;
        if (_parseError) SetError(ParseMessage);
        else
        {
            ConfirmedValue = value;
            SetError(null);
        }
        LastCommitChangedValue = previousValue != ConfirmedValue;
        Notify(nameof(ConfirmedValue)); Notify(nameof(IsPending));
        _changed(this, true);
        return !HasError;
    }
    /// <summary>Shows the error of unreadable typed text without confirming anything (the delayed error display of the library editor).</summary>
    internal void RevealParseError()
    {
        if (!IsPending || TryParsePendingValue(out _) || _error == ParseMessage) return;
        _revealed = true;
        SetError(ParseMessage);
    }
    internal void SetGeometryError(string? error)
    { if ((!_parseError && !_revealed) || (IsPending && TryParsePendingValue(out _))) SetError(error); }
    private void SetError(string? error)
    { _error = error; if (error is null) _revealed = false; Notify(nameof(Error)); Notify(nameof(HasError)); }
}
