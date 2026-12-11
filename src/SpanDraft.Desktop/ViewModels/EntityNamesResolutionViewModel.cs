using System.Collections.ObjectModel;
using System.Globalization;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>Whether identifiers are resolved before a project is opened or before it is restored.</summary>
public enum EntityNameResolutionContext { Open, Restore }

/// <summary>One conflict of the compatibility dialog; only <see cref="Replacement"/> is editable.</summary>
public sealed class EntityNameResolutionRow : ObservableObject
{
    private readonly EntityNamesResolutionViewModel _owner;
    private string _replacement;
    private string? _error;

    internal EntityNameResolutionRow(EntityNamesResolutionViewModel owner, EntityNameConflict conflict, string type,
        string position)
    {
        _owner = owner;
        Conflict = conflict;
        Type = type;
        Position = position;
        _replacement = conflict.Suggestion ?? "";
    }

    public EntityNameConflict Conflict { get; }
    public Guid Id => Conflict.Id;
    public string OriginalName => Conflict.Name;
    public string Type { get; }
    public string Heading => OriginalName + " · " + Type;
    public string Position { get; }
    /// <summary>Why the identifier must change: reserved, more than three characters, or both.</summary>
    public string Reason => string.Join(" · ", new[]
    {
        Conflict.IsReserved ? Strings.EntityNamesReasonReserved : null,
        Conflict.IsTooLong ? Strings.EntityNamesReasonTooLong : null
    }.OfType<string>());
    public bool TransfersNameToNote => Conflict.TransfersNameToNote;
    public string NoteTransfer => Strings.EntityNamesNoteTransfer;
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
/// Temporary state of the identifier compatibility dialog. It neither owns nor changes a project session: confirmation only yields
/// the validated mapping from entity ID to new name.
/// </summary>
public sealed class EntityNamesResolutionViewModel : ObservableObject
{
    private readonly EditorDocument _document;
    private bool _canConfirm;

    public EntityNamesResolutionViewModel(EditorDocument document, IReadOnlyList<EntityNameConflict> conflicts,
        ResultPresentationOptions options, EntityNameResolutionContext context)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(conflicts);
        ArgumentNullException.ThrowIfNull(options);
        _document = document;
        Context = context;
        var unit = options.Profile[QuantityKind.BeamLength];
        string Format(Length length) => QuantityFormatter.FormatInputNumber(length.Meters, unit, options);
        Rows = new ReadOnlyCollection<EntityNameResolutionRow>(conflicts.Select(c => new EntityNameResolutionRow(this, c,
            TypeName(c.Kind),
            (c.End is { } end ? Format(c.Start) + " … " + Format(end) : Format(c.Start)) + " " + unit.Symbol)).ToList());
        Revalidate();
    }

    public EntityNameResolutionContext Context { get; }
    public IReadOnlyList<EntityNameResolutionRow> Rows { get; }
    public string Title => Strings.EntityNamesTitle;
    public string Explanation => Strings.EntityNamesExplanation;
    public string Unchanged => Strings.EntityNamesUnchanged;
    public string ConfirmLabel => Context == EntityNameResolutionContext.Restore
        ? Strings.EntityNamesUpdateAndRestore : Strings.EntityNamesUpdateAndOpen;
    public string CancelLabel => Strings.Cancel;

    public bool CanConfirm { get => _canConfirm; private set => Set(ref _canConfirm, value); }

    /// <summary>The validated mapping, or null while any replacement is invalid.</summary>
    public IReadOnlyDictionary<Guid, string>? Confirm() =>
        CanConfirm ? Rows.ToDictionary(r => r.Id, r => r.Replacement.Trim()) : null;

    internal void Revalidate()
    {
        var errors = EntityNameResolution.Validate(_document, Rows.Select(r => r.Conflict).ToArray(),
            Rows.ToDictionary(r => r.Id, r => (string?)r.Replacement));
        for (int i = 0; i < Rows.Count; i++) Rows[i].Error = Message(errors[i]);
        CanConfirm = errors.All(e => e == ReplacementNameError.None);
    }

    private static string? Message(ReplacementNameError error) => error switch
    {
        ReplacementNameError.Empty => Strings.EmptyEntityName,
        ReplacementNameError.Reserved => Strings.ReservedEntityName,
        ReplacementNameError.TooLong => Strings.EntityNameTooLong,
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
