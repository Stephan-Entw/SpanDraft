using System.Collections.Immutable;
using SpanDraft.Import;

namespace SpanDraft.Tests;

// Builds raw documents that state exactly the source facts a placement test needs.
internal sealed class CadPlacementDocument
{
    private readonly List<(RawBlock Block, List<RawEntityId> Entities)> blocks = [];
    private readonly List<RawEntity> entities = [];
    private readonly List<CadDiagnostic> diagnostics = [];

    internal CadPlacementDocument() => Model = Block(RawBlockKind.ModelSpace);

    internal RawBlockId Model { get; }

    internal RawBlockId Block(RawBlockKind kind = RawBlockKind.Definition, RawPoint basePoint = default,
        RawPresence basePresence = RawPresence.Stored)
    {
        var id = new RawBlockId(blocks.Count + 1);
        blocks.Add((new(id, $"B{id.Value}", kind, new("BLOCK"), new(basePresence, basePoint), 0, default, default,
            default, false, false, null, null, []), []));
        return id;
    }

    internal RawEntityId Add(RawBlockId block, RawGeometry geometry, RawSupport support = RawSupport.Extracted,
        RawEntityRole role = RawEntityRole.Drawing)
    {
        var id = new RawEntityId(entities.Count + 1);
        entities.Add(new(id, block, null, role, new(geometry.GetType().Name), support, null, null, default,
            new(RawLineTypeMode.ByLayer, null, null, 1), geometry));
        blocks[block.Value - 1].Entities.Add(id);
        return id;
    }

    internal void Lose(RawEntityId entity, CadImpact impact) => diagnostics.Add(new(CadDiagnosticCode.InvalidField,
        CadDiagnosticSeverity.Warning, CadReadStep.Extraction, impact, new(Entity: entity), "Source loss."));

    internal RawCadDocument Build() => new(CadEncoding.DxfAscii, default, new(default, default, default, default, default, default),
        [], [], [], [.. blocks.Select(b => b.Block with { Entities = [.. b.Entities] })], [.. entities], [.. diagnostics]);

    internal static RawLine Line(double x1, double y1, double x2, double y2, double z1 = 0, double z2 = 0) =>
        new(new(x1, y1, z1), new(x2, y2, z2), new(0, 0, 1), 0);

    internal static RawInsert Insert(RawBlockId target, RawPoint at = default, double rotation = 0,
        RawVector? scale = null, RawVector? normal = null, int rows = 1, int columns = 1, double rowSpacing = 0,
        double columnSpacing = 0, RawReferenceStatus status = RawReferenceStatus.Resolved, RawClip? clip = null,
        RawAngleUnit unit = RawAngleUnit.Radians) =>
        new(new(status, target, null), at, new(rotation, unit), scale ?? new(1, 1, 1), normal ?? new(0, 0, 1),
            rows, columns, rowSpacing, columnSpacing, [], clip is null ? default : RawField<RawClip>.Stored(clip));

    internal static RawClip Clip() => new(ImmutableArray.Create(new RawPlanePoint(0, 0), new RawPlanePoint(1, 1)),
        default, new(0, 0, 1), true, false, false, default, default, default, default, default);
}
