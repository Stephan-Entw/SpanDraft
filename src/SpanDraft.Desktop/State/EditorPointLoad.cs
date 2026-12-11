using SpanDraft.Core.Loads;
using SpanDraft.Core.Units;

namespace SpanDraft.Desktop.State;

/// <summary>Desktop identity and order only; Core loads never carry these IDs.</summary>
public abstract record EditorPointLoad(Guid Id, Length Position, string Name)
{
    private string _name = EntityNaming.Normalize(Name);
    public string Name { get => _name; init => _name = EntityNaming.Normalize(value); }

    private string? _note;
    /// <summary>The optional engineering note; normalized by <see cref="EntityNote.Normalize"/>, never mechanical.</summary>
    public string? Note { get => _note; init => _note = EntityNote.Normalize(value); }

    /// <summary>What <see cref="Position"/> is measured from; null means a fixed distance from the beam start.</summary>
    public PositionRef? Reference { get; init; }
    public PositionRef EffectiveReference => Reference ?? new PositionRef.FromBeamStart(Position);
    public abstract PointLoadKind Kind { get; }
    public abstract double Value { get; }
    public abstract BeamLoad ToCore();

    public static EditorPointLoad Create(Guid id, Length position, PointLoadKind kind, double value, string name,
        string? note = null) => kind switch
    {
        PointLoadKind.Force => new EditorPointForce(id, position, Force.FromNewtons(value), name) { Note = note },
        PointLoadKind.Moment => new EditorPointMoment(id, position, Moment.FromNewtonMeters(value), name) { Note = note },
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}

public sealed record EditorPointForce(Guid Id, Length Position, Force Force, string Name) : EditorPointLoad(Id, Position, Name)
{
    public override PointLoadKind Kind => PointLoadKind.Force;
    public override double Value => Force.Newtons;
    public override BeamLoad ToCore() => new PointForce(Position, Force);
}

public sealed record EditorPointMoment(Guid Id, Length Position, Moment Moment, string Name) : EditorPointLoad(Id, Position, Name)
{
    public override PointLoadKind Kind => PointLoadKind.Moment;
    public override double Value => Moment.NewtonMeters;
    public override BeamLoad ToCore() => new PointMoment(Position, Moment);
}

public enum PointLoadKind { Force, Moment }
public enum LoadInteraction { Neutral, Placement, NewDraft, EditDraft, Drag }
public sealed record PointLoadPreview(Length Position, PointLoadKind Kind, double Value, bool IsInvalid = false);
