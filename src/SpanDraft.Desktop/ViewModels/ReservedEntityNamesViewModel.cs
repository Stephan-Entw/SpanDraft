using System.Collections.ObjectModel;
using System.Globalization;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>Whether reserved names are resolved before a project is opened or before it is restored.</summary>
public enum ReservedNameResolutionContext { Open, Restore }

/// <summary>One conflict of the compatibility dialog; only <see cref="Replacement"/> is editable.</summary>
public sealed class ReservedEntityNameRow : ObservableObject
{
    private readonly ReservedEntityNamesViewModel _owner;
    private string _replacement;
    private string? _error;

    internal ReservedEntityNameRow(ReservedEntityNamesViewModel owner, ReservedNameConflict conflict, string type,
        string position)
    {
        _owner = owner;
        Conflict = conflict;
        Type = type;
        Position = position;
        _replacement = conflict.Suggestion ?? "";
    }

    public ReservedNameConflict Conflict { get; }
    public Guid Id => Conflict.Id;
    public string OriginalName => Conflict.Name;
    public string Type { get; }
    public string Heading => OriginalName + " · " + Type;
    public string Position { get; }
    public string InputName => string.Format(CultureInfo.CurrentUICulture, Strings.ReplacementNameInput, OriginalName);

    public string Replacement
    {
        get => _replacement;
        set { if (Set(ref _replacement, value ?? "")) _owner.Revalidate(); }
    }

    public string? Error { get => _error; internal set { if (Set(ref _error, value)) Notify(nameof(HasError)); } }
    public bool HasError => _error is not null;
}

/// <summary>
/// Temporary state of the reserved-name dialog. It neither owns nor changes a project session: confirmation only yields
/// the validated mapping from entity ID to new name.
/// </summary>
public sealed class ReservedEntityNamesViewModel : ObservableObject
{
    private readonly EditorDocument _document;
    private bool _canConfirm;

    public ReservedEntityNamesViewModel(EditorDocument document, IReadOnlyList<ReservedNameConflict> conflicts,
        ResultPresentationOptions options, ReservedNameResolutionContext context)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(conflicts);
        ArgumentNullException.ThrowIfNull(options);
        _document = document;
        Context = context;
        var unit = options.Profile[QuantityKind.BeamLength];
        string Format(Length length) => QuantityFormatter.FormatInputNumber(length.Meters, unit, options);
        Rows = new ReadOnlyCollection<ReservedEntityNameRow>(conflicts.Select(c => new ReservedEntityNameRow(this, c,
            TypeName(c.Kind),
            (c.End is { } end ? Format(c.Start) + " … " + Format(end) : Format(c.Start)) + " " + unit.Symbol)).ToList());
        Revalidate();
    }

    public ReservedNameResolutionContext Context { get; }
    public IReadOnlyList<ReservedEntityNameRow> Rows { get; }
    public string Title => Strings.ReservedNamesTitle;
    public string Explanation => Strings.ReservedNamesExplanation;
    public string Unchanged => Strings.ReservedNamesUnchanged;
    public string ConfirmLabel => Context == ReservedNameResolutionContext.Restore
        ? Strings.ReservedNamesRenameAndRestore : Strings.ReservedNamesRenameAndOpen;
    public string CancelLabel => Strings.Cancel;

    public bool CanConfirm { get => _canConfirm; private set => Set(ref _canConfirm, value); }

    /// <summary>The validated mapping, or null while any replacement is invalid.</summary>
    public IReadOnlyDictionary<Guid, string>? Confirm() =>
        CanConfirm ? Rows.ToDictionary(r => r.Id, r => r.Replacement.Trim()) : null;

    internal void Revalidate()
    {
        var errors = ReservedEntityNameResolution.Validate(_document, Rows.Select(r => r.Conflict).ToArray(),
            Rows.ToDictionary(r => r.Id, r => (string?)r.Replacement));
        for (int i = 0; i < Rows.Count; i++) Rows[i].Error = Message(errors[i]);
        CanConfirm = errors.All(e => e == ReplacementNameError.None);
    }

    private static string? Message(ReplacementNameError error) => error switch
    {
        ReplacementNameError.Empty => Strings.EmptyEntityName,
        ReplacementNameError.Reserved => Strings.ReservedEntityName,
        ReplacementNameError.TooLong => Strings.ReplacementNameTooLong,
        ReplacementNameError.Duplicate => Strings.DuplicateEntityName,
        _ => null
    };

    private static string TypeName(AutoNameKind kind) => kind switch
    {
        AutoNameKind.Support => Strings.Support,
        AutoNameKind.Force => Strings.PointForce,
        AutoNameKind.Moment => Strings.Moment,
        AutoNameKind.DistributedLoad => Strings.DistributedLoad,
        AutoNameKind.MomentRelease => Strings.MomentRelease,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
