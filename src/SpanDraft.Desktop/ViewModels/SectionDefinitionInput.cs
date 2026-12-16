using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>Typing is transient. Only Commit can change the confirmed SI value.</summary>
public sealed class SectionDefinitionInput : ObservableObject
{
    internal sealed record Snapshot(double? ConfirmedValue, bool HasInteracted);
    internal event Action? BeforeCommittedValueChange;
    internal event Action<double>? CommittingValidEdit;
    private readonly Action<SectionDefinitionInput, bool> _changed;
    private readonly bool _nonnegative;
    private readonly Func<bool>? _isBusy;
    internal Func<double, double>? Normalize { get; init; }
    internal Func<double, string>? FormatValue { get; init; }
    private string Format(double value) => FormatValue?.Invoke(value) ?? InputQuantityFormatter.FormatExact(value, Unit);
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
                // A revealed error stays while the text is still invalid and disappears the moment it becomes valid.
                if (_revealed && TryParsePendingValue(out _)) { _revealed = false; SetError(null); }
                _changed(this, false);
            }
        }
    }
    public double? ConfirmedValue { get; private set; }
    public bool IsPending => PendingText != _committedText;
    internal void RefreshFormattedValue()
    {
        if (IsPending || HasError || ConfirmedValue is not { } value) return;
        _pendingText = _committedText = Format(value);
        Notify(nameof(PendingText));
    }
    public bool HasInteracted { get; private set; }
    public bool HasParseError => _parseError;
    public string? Error => _error;
    public bool HasError => Error is not null;
    internal bool TryParsePendingValue(out double value) => InputQuantityFormatter.TryParse(PendingText, Unit, out value)
        && (Normalize is not null || (_nonnegative ? value >= 0 : value > 0));
    internal Snapshot Capture() => new(ConfirmedValue, HasInteracted);
    internal void Restore(Snapshot snapshot)
    {
        ConfirmedValue = snapshot.ConfirmedValue;
        HasInteracted = snapshot.HasInteracted;
        _pendingText = _committedText = ConfirmedValue is { } value ? Format(value) : "";
        _parseError = false;
        LastCommitChangedValue = false;
        SetError(null);
        Notify(nameof(PendingText)); Notify(nameof(ConfirmedValue)); Notify(nameof(IsPending)); Notify(nameof(HasInteracted));
    }
    /// <summary>Puts typed, unconfirmed text back after a history step restored the confirmed values.</summary>
    internal void RestorePendingText(string text)
    {
        if (text == _pendingText) return;
        _pendingText = text;
        _parseError = !TryParsePendingValue(out _);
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
        if (!invalid && Normalize is { } normalize) value = normalize(value);
        if (!invalid)
        {
            if (ConfirmedValue != value) BeforeCommittedValueChange?.Invoke();
            if (IsPending) CommittingValidEdit?.Invoke(value);
        }
        HasInteracted = true;
        _committedText = PendingText;
        _parseError = invalid;
        if (_parseError) SetError(Normalize is not null ? Strings.InvalidInstallationAngle
            : _nonnegative ? Strings.NonnegativeInput : Strings.PositiveInput);
        else
        {
            ConfirmedValue = value;
            if (Normalize is not null)
            {
                _pendingText = _committedText = Format(value);
                Notify(nameof(PendingText));
            }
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
        if (!IsPending || TryParsePendingValue(out _) || HasError) return;
        _revealed = true;
        SetError(Normalize is not null ? Strings.InvalidInstallationAngle : _nonnegative ? Strings.NonnegativeInput : Strings.PositiveInput);
    }
    internal void SetGeometryError(string? error) { if (!_parseError) SetError(error); }
    private void SetError(string? error)
    { _error = error; if (error is null) _revealed = false; Notify(nameof(Error)); Notify(nameof(HasError)); }
}
