using System.Collections.Immutable;
using ACadSharp;
using ACadSharp.Blocks;
using ACadSharp.Entities;
using ACadSharp.Objects;
using ACadSharp.Tables;
using CSMath;

namespace SpanDraft.Import.Reader;

internal sealed partial class CadExtraction(
    CadDocument document, CadEncoding encoding, string? dwgVersion, DxfSource? dxf, DwgSource? dwg,
    CadReadBudget budget, CadReadLog log, CancellationToken token)
{
    private readonly Dictionary<BlockRecord, RawBlockId> blocks = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Layer, RawLayerId> layers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LineType, RawLineTypeId> lineTypes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Layout, RawLayoutId> layouts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Insert, List<AttributeEntity>> insertAttributes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Entity, EntityEntry> index = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<BlockRecord, List<EntityEntry>> members = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<BlockRecord, DxfRecord> blockSources = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<DxfRecord> matched = [];
    private readonly HashSet<BlockRecord> pictures = new(ReferenceEqualityComparer.Instance);
    private readonly List<RawEntity> entities = [];
    // Eligibility must not depend on the bounded diagnostic log, which can omit entries.
    private readonly HashSet<RawEntityId> unavailable = [];
    private readonly Dictionary<RawBlockId, List<(RawEntityId Id, long Position)>> blockEntities = [];
    private readonly record struct EntityEntry(Entity Entity, RawEntityId Id, BlockRecord Block, RawEntityId? Parent);
    private readonly Dictionary<Entity, DxfRecord> bindings = new(ReferenceEqualityComparer.Instance);
    private BlockRecord? model;
    private RawBlockId? unassigned;

    public RawCadDocument? Extract()
    {
        foreach (var block in document.BlockRecords)
        {
            Check();
            var id = new RawBlockId(blocks.Count + 1);
            blocks.Add(block, id);
            members.Add(block, []);
            blockEntities.Add(id, []);
            if (string.Equals(block.Name, BlockRecord.ModelSpaceName, StringComparison.OrdinalIgnoreCase))
                model ??= block;
            foreach (var entity in block.Entities)
                Index(entity, block, null);
        }

        if (model is null)
        {
            Report(CadDiagnosticCode.MissingDocumentStructure, CadImpact.ContourCompletenessUncertain, default,
                "The decoded drawing has no identifiable Model Space.", severity: CadDiagnosticSeverity.Error);
            return null;
        }

        foreach (var layer in document.Layers)
        {
            Check();
            layers.Add(layer, new(layers.Count + 1));
        }
        foreach (var lineType in document.LineTypes)
        {
            Check();
            lineTypes.Add(lineType, new(lineTypes.Count + 1));
        }
        if (document.Layouts is { } documentLayouts)
            foreach (var layout in documentLayouts)
            {
                Check();
                layouts.Add(layout, new(layouts.Count + 1));
            }

        if (dxf is not null)
            MatchSources();
        else
            ReportOpaqueNamedObjects();
        foreach (var item in index.Values)
        {
            token.ThrowIfCancellationRequested();
            ExtractEntity(item);
        }
        if (dxf is not null)
            RetainUnmatchedGraphics();
        MarkCycles();

        var rawBlocks = Collect(blocks.Keys, ExtractBlock);
        if (unassigned is { } unresolved)
            rawBlocks = rawBlocks.Add(new(unresolved, "Unassigned", RawBlockKind.Unassigned, new("UNASSIGNED"),
                default, 0, default, default, default, false, false, null, null, OrderedIds(unresolved)));

        var header = ExtractHeader();
        var rawLayers = Collect(layers, item => new RawLayer(item.Value, budget.Text(item.Key.Name)!,
            ReaderOrigin(item.Key), (int)item.Key.Flags, item.Key.IsOn, item.Key.PlotFlag, LineTypeUse(item.Key.LineType, 1)));
        var rawLineTypes = Collect(lineTypes, item => new RawLineType(item.Value, budget.Text(item.Key.Name)!,
            ReaderOrigin(item.Key), budget.Text(item.Key.Description), item.Key.PatternLength,
            Collect(item.Key.Segments, segment => new RawLineTypeSegment(segment.Length, (int)segment.Flags,
                XY(segment.Offset), new(segment.Rotation), segment.Scale, segment.ShapeNumber,
                budget.Text(segment.Text), budget.Text(segment.Style?.Name)), 64)));
        var rawLayouts = Collect(layouts, item => new RawLayout(item.Value, budget.Text(item.Key.Name)!,
            ReaderOrigin(item.Key), item.Key.TabOrder, (int)item.Key.LayoutFlags,
            item.Key.AssociatedBlock is { } associated && blocks.TryGetValue(associated, out var associatedId) ? associatedId : null));
        return new(encoding, dxf?.Version ?? (dwgVersion is null ? default : RawField<string>.Stored(dwgVersion)),
            header, rawLayers, rawLineTypes, rawLayouts, rawBlocks, [.. entities], log.Snapshot());
    }

    private RawHeader ExtractHeader()
    {
        if (dxf is not null)
        {
            if (dxf.Version.Presence == RawPresence.Unavailable)
                Report(CadDiagnosticCode.InvalidField, CadImpact.OptionalInformation, new(Field: "$ACADVER"),
                    "The drawing has more than one declaration of its CAD version.");
            if (dxf.LineTypeScale.Presence == RawPresence.Unavailable)
                Report(CadDiagnosticCode.InvalidField, CadImpact.OptionalInformation, new(Field: "$LTSCALE"),
                    "The drawing header has an invalid or repeated line type scale.");
            foreach (var (name, field) in dxf.Header)
                if (field.Presence == RawPresence.Unavailable)
                    Report(CadDiagnosticCode.InvalidField, CadImpact.OptionalInformation, new(Field: name),
                        "The drawing header has an invalid or repeated field.");
            return new(dxf.Header.GetValueOrDefault("$INSUNITS"), dxf.Header.GetValueOrDefault("$MEASUREMENT"),
                dxf.Header.GetValueOrDefault("$LUNITS"),
                dxf.LineTypeScale, dxf.Header.GetValueOrDefault("$PSLTSCALE"), dxf.Header.GetValueOrDefault("$MSLTSCALE"));
        }

        var header = document.Header;
        return new(IsModernDwg ? RawField<int>.Stored((int)header.InsUnits) : default,
            RawField<int>.Read((int)header.MeasurementUnits), RawField<int>.Read((int)header.LinearUnitFormat),
            RawField<double>.Read(header.LineTypeScale), RawField<int>.Read((int)header.PaperSpaceLineTypeScaling), default);
    }

    private bool IsModernDwg => encoding == CadEncoding.Dwg && string.CompareOrdinal(dwgVersion, "AC1015") >= 0;

    private void Index(Entity entity, BlockRecord block, RawEntityId? parent)
    {
        Check();
        var item = new EntityEntry(entity, new(index.Count + 1), block, parent);
        if (!index.TryAdd(entity, item))
        {
            Report(CadDiagnosticCode.SourceInventoryMismatch, CadImpact.ContourCompletenessUncertain, new(blocks[block]),
                "The reader exposed the same entity from more than one owner.");
            return;
        }

        if (parent is null)
            members[block].Add(item);
        if (entity is Dimension { Block: { } picture })
            pictures.Add(picture);
        if (entity is Insert insert)
        {
            insertAttributes.Add(insert, []);
            foreach (var attribute in insert.Attributes)
            {
                insertAttributes[insert].Add(attribute);
                Index(attribute, block, item.Id);
            }
        }
    }

    private void MatchSources()
    {
        var source = dxf!;
        var blockNames = blocks.Keys.GroupBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var layoutNames = layouts.Keys.GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var sourceByBlock = new Dictionary<BlockRecord, List<DxfRecord>>(ReferenceEqualityComparer.Instance);
        var ownerBySource = new Dictionary<DxfRecord, BlockRecord>();
        var graphicsByHandle = new Dictionary<ulong, DxfRecord>();

        foreach (var duplicate in source.HandleCounts.Where(p => p.Value > 1))
            Report(CadDiagnosticCode.AmbiguousReference, CadImpact.ContourCompletenessUncertain, default,
                $"The DXF contains a repeated source handle {duplicate.Key:X}.");
        foreach (var duplicate in sourceBlockNameCounts.Where(pair => pair.Value > 1))
            Report(CadDiagnosticCode.AmbiguousReference, CadImpact.ReferenceUnresolved, default,
                $"The DXF contains more than one definition for block '{duplicate.Key}'.");
        foreach (var item in source.Blocks)
            if (item.Name is { } name && sourceBlockNameCounts[name] == 1 &&
                blockNames.TryGetValue(name, out var candidates) && candidates.Length == 1)
                blockSources.Add(candidates[0], item);

        foreach (var item in source.Graphics)
        {
            token.ThrowIfCancellationRequested();
            var block = SourceBlock(item, blockNames, layoutNames);
            if (block is not null)
            {
                ownerBySource.Add(item, block);
                if (!sourceByBlock.TryGetValue(block, out var records))
                    sourceByBlock.Add(block, records = []);
                records.Add(item);
            }
            if (item.Handle is { } handle && UniqueHandle(handle))
                graphicsByHandle.TryAdd(handle, item);
        }

        foreach (var entry in index.Values)
        {
            if (entry.Parent is not null)
                continue;
            if (graphicsByHandle.TryGetValue(entry.Entity.Handle, out var item) && TypeMatches(entry.Entity, item) &&
                ownerBySource.TryGetValue(item, out var owner) && ReferenceEquals(owner, entry.Block))
                Bind(entry.Entity, item);
        }

        ReconcileAttributes();
        foreach (var (block, items) in members)
            if (sourceByBlock.TryGetValue(block, out var records) && records.Count == items.Count)
            {
                // A handleless position is usable only inside a complete typed sequence with consistent handle anchors.
                if (items.Select((entry, i) => Compatible(entry.Entity, records[i])).All(value => value))
                    for (int i = 0; i < items.Count; i++)
                        if (!bindings.ContainsKey(items[i].Entity) && records[i].Handle is null or 0)
                            Bind(items[i].Entity, records[i]);
            }

        foreach (var entry in index.Values)
        {
            if (entry.Entity is not Insert insert || !bindings.TryGetValue(insert, out var insertSource))
                continue;
            var attributes = insertAttributes[insert];
            if (attributes.Count == insertSource.Children.Count &&
                attributes.Select((attribute, i) => Compatible(attribute, insertSource.Children[i])).All(value => value))
                for (int i = 0; i < attributes.Count; i++)
                    if (!bindings.ContainsKey(attributes[i]))
                        Bind(attributes[i], insertSource.Children[i]);
        }
        foreach (var graphic in source.Graphics)
            if (graphic.Block is { } blockSource && !matched.Contains(graphic))
                incompleteBlockSources.Add(blockSource);
    }

    private void ReconcileAttributes()
    {
        // Some DXF writers give an ATTRIB its containing space as owner. The INSERT
        // flag and the handle-anchored, closed sequence establish its instance role.
        var moved = new HashSet<Entity>(ReferenceEqualityComparer.Instance);
        foreach (var (insert, decodedAttributes) in insertAttributes)
        {
            if (decodedAttributes.Count != 0 || !bindings.TryGetValue(insert, out var source) ||
                !source.AttributesFollow || source.Handle is not > 0 || source.SequenceEnd?.Owner != source.Handle)
                continue;
            var parent = index[insert];
            var attributes = new List<(AttributeEntity Entity, DxfRecord Source)>();
            foreach (var child in source.Children)
            {
                token.ThrowIfCancellationRequested();
                if (child.Handle is not > 0 || !UniqueHandle(child.Handle.Value) ||
                    (child.Owner != source.Handle && child.Owner != source.Owner) ||
                    document.GetCadObject<AttributeEntity>(child.Handle.Value) is not { } entity ||
                    !index.TryGetValue(entity, out var decoded) || decoded.Parent is not null ||
                    !ReferenceEquals(decoded.Block, parent.Block) || moved.Contains(entity))
                    break;
                attributes.Add((entity, child));
            }
            if (attributes.Count != source.Children.Count)
                continue;

            foreach (var (entity, child) in attributes)
            {
                decodedAttributes.Add(entity);
                var decoded = index[entity];
                index[entity] = decoded with { Parent = parent.Id };
                Bind(entity, child);
                moved.Add(entity);
            }
        }
        foreach (var entries in members.Values)
            entries.RemoveAll(entry => moved.Contains(entry.Entity));
    }

    private bool Compatible(Entity entity, DxfRecord source) =>
        TypeMatches(entity, source) && (bindings.TryGetValue(entity, out var found) ? ReferenceEquals(found, source)
            : source.Handle is null or 0 || UniqueHandle(source.Handle.Value) && source.Handle == entity.Handle);

    private bool UniqueHandle(ulong handle) => dxf?.HandleCounts.GetValueOrDefault(handle) == 1;

    private void Bind(Entity entity, DxfRecord source)
    {
        if (matched.Add(source))
            bindings.Add(entity, source);
    }

    private static bool TypeMatches(Entity entity, DxfRecord source) =>
        string.Equals(entity.ObjectName, source.Type, StringComparison.Ordinal) ||
        entity is Insert && source.Type == "MINSERT";

    private BlockRecord? SourceBlock(DxfRecord source, Dictionary<string, BlockRecord[]> named,
        Dictionary<string, Layout[]> namedLayouts)
    {
        BlockRecord? result = null;
        if (source.Block is { } parent)
            return parent.Name is { } blockName && sourceBlockNameCounts.GetValueOrDefault(blockName) == 1 &&
                named.TryGetValue(blockName, out var fromBlock) && fromBlock.Length == 1 ? fromBlock[0] : null;
        if (source.Owner is > 0)
        {
            if (!UniqueHandle(source.Owner.Value) || !dxf!.BlockRecordNames.TryGetValue(source.Owner.Value, out string? ownerName) ||
                !named.TryGetValue(ownerName, out var byOwner) || byOwner.Length != 1)
                return null;
            result = byOwner[0];
        }
        if (source.Layout is { } layoutName)
        {
            if (!namedLayouts.TryGetValue(layoutName, out var matchingLayouts) || matchingLayouts.Length != 1 ||
                result is not null && !ReferenceEquals(result, matchingLayouts[0].AssociatedBlock))
                return null;
            result ??= matchingLayouts[0].AssociatedBlock;
        }
        if (source.PaperSpace == 1)
        {
            if (ReferenceEquals(result, model))
                return null;
            return result ?? (named.TryGetValue(BlockRecord.PaperSpaceName, out var paper) && paper.Length == 1 ? paper[0] : null);
        }
        return result ?? model;
    }

    private void ExtractEntity(EntityEntry item)
    {
        var entity = item.Entity;
        var blockId = blocks[item.Block];
        var scope = new CadDiagnosticScope(blockId, item.Id);
        var source = bindings.GetValueOrDefault(entity);
        var origin = source?.Origin(source.Handle is > 0 && UniqueHandle(source.Handle.Value)) ?? ReaderOrigin(entity);
        var location = Location(entity);
        var support = RawSupport.Extracted;
        RawGeometry geometry;
        var markerIssue = source is null ? null : SubclassMarkerIssue(source);
        var unusableGroup = source?.InvalidGroup ?? source?.MissingRequiredGroup ??
            (markerIssue is null && source is not null && PlacedFromSource(source) ? source.InsertPlacementIssue : null) ??
            RepeatedGeometryIssue(entity, source);
        double? elevation = null;
        if (source is not null && IgnoresElevation(source))
        {
            if (CanApplyElevation(source))
                elevation = source.Elevation;
            else
                unusableGroup ??= 38;
        }
        if (unusableGroup is not null || markerIssue is not null)
        {
            geometry = new RawUnsupported(origin.SourceType);
            support = RawSupport.Incomplete;
            if (markerIssue is not null)
                ReportSubclassMarkers(scope, origin, markerIssue);
            if (unusableGroup is not null)
                Report(CadDiagnosticCode.InvalidField, CadImpact.GeometryUnavailable, scope with { Field = $"DXF group {unusableGroup}" },
                    "A required DXF group is missing, invalid, ambiguous, or inconsistent with the decoded count.", origin);
            location = null;
        }
        else
        {
            geometry = Geometry(item, source, scope, origin);
            if (elevation is { } depth)
            {
                geometry = Elevate(geometry, depth);
                location = location is { } at ? at with { Point = at.Point with { Z = depth } } : null;
            }
            // An ARC centre and an INSERT point may come from the DXF record instead of the decoded entity.
            if (geometry is RawArc arc)
                location = new(arc.Center, RawFrame.Object);
            else if (geometry is RawInsert placed)
                location = new(placed.InsertionPoint, RawFrame.Object);
            if (geometry is RawUnsupported)
            {
                support = RawSupport.Unsupported;
                bool unavailable = entity is UnknownEntity or ProxyEntity;
                Report(CadDiagnosticCode.UnsupportedEntity, CadImpact.GeometryUnavailable, scope,
                    "The graphic has no supported raw geometry contract.", origin, location, loss: unavailable);
            }
            if (dxf is not null && source is null && (entity.Handle != 0 || item.Parent is null))
            {
                support = RawSupport.Incomplete;
                Report(CadDiagnosticCode.SourceInventoryMismatch, CadImpact.ContourCompletenessUncertain, scope,
                    "The decoded entity could not be tied to a unique source record.", origin, location);
            }
            if (geometry is RawPolyline { OrderReliable: false } ||
                geometry is RawSpline { Weights.Presence: RawPresence.Unavailable } ||
                geometry is RawInsert { Clip.Presence: RawPresence.Unavailable })
                support = RawSupport.Incomplete;
            if (support == RawSupport.Extracted &&
                geometry is RawPolyline { Kind: RawPolylineKind.PolygonMesh or RawPolylineKind.PolyfaceMesh })
                support = RawSupport.Unsupported;
            if (dxf is null && entity is Circle { Radius: MathHelper.Epsilon })
            {
                support = RawSupport.Incomplete;
                Report(CadDiagnosticCode.FieldUnavailable, CadImpact.GeometryUnavailable, scope with { Field = "Radius" },
                    "This DWG radius equals the replacement value the reader uses for nonpositive source radii.", origin, location);
            }
            // ACadSharp 3.8.60 silently replaces an out-of-range DWG ellipse ratio by one of these exact values.
            // A stored value cannot be told from a replacement, so neither is verified geometry.
            if (dxf is null && entity is Ellipse { RadiusRatio: MathHelper.Epsilon or 1 })
            {
                support = RawSupport.Incomplete;
                Report(CadDiagnosticCode.FieldUnavailable, CadImpact.GeometryUnavailable, scope with { Field = "Ratio" },
                    "This DWG ratio equals a value the reader substitutes for out-of-range source ratios and is not verified.", origin, location);
            }
            // ACadSharp 3.8.60 retains a zero DWG scale factor that earlier versions rejected.
            if (dxf is null && entity is Insert insert && (insert.XScale == 0 || insert.YScale == 0 || insert.ZScale == 0))
            {
                support = RawSupport.Incomplete;
                Report(CadDiagnosticCode.InvalidField, CadImpact.GeometryUnavailable, scope with { Field = "Scale" },
                    "A zero DWG INSERT scale factor is not usable geometry.", origin, location);
            }
        }

        if (support == RawSupport.Extracted && unavailable.Contains(item.Id))
            support = RawSupport.Incomplete;

        var role = item.Parent is not null ? RawEntityRole.InsertAttribute
            : entity is AttributeDefinition ? RawEntityRole.AttributeDefinition
            : pictures.Contains(item.Block) ? RawEntityRole.DimensionPicture : RawEntityRole.Drawing;
        var layer = entity.Layer;
        entities.Add(new(item.Id, blockId, item.Parent, role, origin, support,
            layer is not null && layers.TryGetValue(layer, out var id) ? id : null,
            budget.Text(layer?.Name ?? source?.Layer), source?.Invisible is { } invisible
                ? RawField<bool>.Stored(invisible) : RawField<bool>.Read(entity.IsInvisible),
            LineTypeUse(entity.LineType, entity.LineTypeScale), geometry, location));
        if (item.Parent is null)
            blockEntities[blockId].Add((item.Id, source?.Position ?? long.MaxValue));
    }

    private bool PlacedFromSource(DxfRecord source) => !dxf!.RequiresSubclassMarkers && source.Type == "INSERT";

    // Why the subclass markers of a record make its geometry unusable, or null.
    private string? SubclassMarkerIssue(DxfRecord source) => dxf!.RequiresSubclassMarkers
        ? !source.HasSubclassMarkers || source.Type == "POLYLINE" && source.Children.Any(child => !child.HasSubclassMarkers)
            ? "An R13 or later DXF record lacks its subclass markers or has contradicting ones. Its geometry is not usable."
            : null
        : source is { Type: "INSERT", HasSubclassGroup: true }
            ? "A pre-R13 DXF INSERT carries subclass markers, which its format does not define. Its placement is not usable."
            : null;

    private void ReportSubclassMarkers(CadDiagnosticScope scope, RawOrigin origin, string description) =>
        Report(CadDiagnosticCode.InvalidField, CadImpact.GeometryUnavailable, scope with { Field = "DXF subclass markers" },
            description, origin);

    private bool IgnoresElevation(DxfRecord source) => !dxf!.RequiresSubclassMarkers &&
        (source.HasIgnoredElevation || source.Type == "POLYLINE" && source.Children.Any(child => child.HasIgnoredElevation));

    // Group 38 exists only before R11. Other forms than a single value for absent Z coordinates are not interpreted.
    private bool CanApplyElevation(DxfRecord source) => !dxf!.Legacy &&
        source.Type is "LINE" or "CIRCLE" or "ARC" or "INSERT" && source.ElevationReplacesDepth;

    // The points of an OCS record keep their frame; the elevation is their Z coordinate there.
    private static RawGeometry Elevate(RawGeometry geometry, double z) => geometry switch
    {
        RawLine line => line with { Start = line.Start with { Z = z }, End = line.End with { Z = z } },
        RawArc arc => arc with { Center = arc.Center with { Z = z } },
        RawCircle circle => circle with { Center = circle.Center with { Z = z } },
        RawInsert insert => insert with { InsertionPoint = insert.InsertionPoint with { Z = z } },
        _ => geometry,
    };

    private void RetainUnmatchedGraphics()
    {
        var named = blocks.Keys.GroupBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var namedLayouts = layouts.Keys.GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var layerNames = layers.Keys.GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        foreach (var missing in dxf!.Graphics)
        {
            token.ThrowIfCancellationRequested();
            if (matched.Contains(missing))
                continue;
            Check();
            var blockId = SourceBlock(missing, named, namedLayouts) is { } block ? blocks[block] : GetUnassigned();
            var id = new RawEntityId(entities.Count + 1);
            var origin = missing.Origin(missing.Handle is > 0 && UniqueHandle(missing.Handle.Value));
            var role = pictures.Any(p => blocks[p] == blockId) ? RawEntityRole.DimensionPicture
                : missing.Type == "ATTDEF" ? RawEntityRole.AttributeDefinition : RawEntityRole.Drawing;
            var layerId = missing.Layer is { } name && layerNames.TryGetValue(name, out var candidates) && candidates.Length == 1
                ? (RawLayerId?)layers[candidates[0]] : null;
            entities.Add(new(id, blockId, null, role, origin, RawSupport.Incomplete, layerId,
                missing.Layer, missing.Invisible is { } invisible ? RawField<bool>.Stored(invisible) : default,
                new(RawLineTypeMode.Unresolved, null, null, 1), new RawUnsupported(missing.Type)));
            blockEntities[blockId].Add((id, missing.Position));
            Report(CadDiagnosticCode.SourceInventoryMismatch, CadImpact.ContourCompletenessUncertain, new(blockId, id),
                "A DXF graphic did not have a uniquely identifiable decoded entity.", origin);
            if (SubclassMarkerIssue(missing) is { } markerIssue)
                ReportSubclassMarkers(new(blockId, id), origin, markerIssue);
            if (missing.InvalidGroup is { } invalidGroup)
                Report(CadDiagnosticCode.InvalidField, CadImpact.GeometryUnavailable, new(blockId, id, $"DXF group {invalidGroup}"),
                    "The reader omitted a graphic with an invalid or ambiguous source group.", origin);
        }
    }

    private RawBlockId GetUnassigned()
    {
        if (unassigned is { } id)
            return id;
        unassigned = new RawBlockId(blocks.Count + 1);
        blockEntities.Add(unassigned.Value, []);
        return unassigned.Value;
    }

    private RawBlock ExtractBlock(BlockRecord block)
    {
        var id = blocks[block];
        var kind = ReferenceEquals(block, model) ? RawBlockKind.ModelSpace :
            block.Layout is not null || block.Name.StartsWith(BlockRecord.PaperSpaceName, StringComparison.OrdinalIgnoreCase)
                ? RawBlockKind.PaperSpace : pictures.Contains(block) ? RawBlockKind.DimensionPicture : RawBlockKind.Definition;
        var layout = block.Layout;
        if (layout is not null && layout.AssociatedBlock is { } other && !ReferenceEquals(block, other))
        {
            Report(CadDiagnosticCode.AmbiguousReference, CadImpact.ReferenceUnresolved, new(id, Field: "Layout"),
                "The layout and block have inconsistent ownership.", ReaderOrigin(block));
            layout = null;
        }
        var origin = ReaderOrigin(block);
        string? markerIssue = null;
        bool elevated = false;
        if (blockSources.TryGetValue(block, out var begin))
        {
            origin = origin with { SourcePosition = begin.Position };
            markerIssue = SubclassMarkerIssue(begin);
            elevated = IgnoresElevation(begin);
        }
        if (markerIssue is not null)
            ReportSubclassMarkers(new(id), origin, markerIssue);
        if (elevated)
            Report(CadDiagnosticCode.InvalidField, CadImpact.GeometryUnavailable, new(id, Field: "DXF group 38"),
                "The elevation of a DXF block is not applied to its base point. The base point is not usable.", origin);
        return new(id, budget.Text(block.Name)!, kind, origin,
            markerIssue is null && !elevated && block.BlockEntity is { } definition
                ? RawField<RawPoint>.Read(Pt(definition.BasePoint)) : RawField<RawPoint>.Unavailable,
            (int)block.Flags, RawField<int>.Read((int)block.Units), RawField<bool>.Read(block.IsExplodable),
            RawField<bool>.Read(block.CanScale), block.IsDynamic, block.BlockEntity?.IsUnloaded ?? false,
            budget.Text(block.BlockEntity?.XRefPath), layout is not null && layouts.TryGetValue(layout, out var layoutId)
                ? layoutId : null, OrderedIds(id));
    }

    private ImmutableArray<RawEntityId> OrderedIds(RawBlockId block)
    {
        var ordered = blockEntities[block];
        // Preserve the reader order whenever the source inventory cannot prove a complete order.
        if (ordered.All(item => item.Position != long.MaxValue))
            return [.. ordered.OrderBy(item => item.Position).Select(item => item.Id)];
        return [.. ordered.Select(item => item.Id)];
    }

    private RawBlockReference Reference(BlockRecord? block, string? name, CadDiagnosticScope scope, RawOrigin origin, bool insert)
    {
        name ??= block?.Name;
        budget.Text(name);
        RawBlockId? id = block is not null && blocks.TryGetValue(block, out var mapped) ? mapped : null;
        RawReferenceStatus status;
        CadDiagnosticCode code;
        if (insert && name is not null && dxf is not null && sourceBlockNameCounts.GetValueOrDefault(name) > 1)
            (status, code, id) = (RawReferenceStatus.Ambiguous, CadDiagnosticCode.AmbiguousReference, null);
        else if (id is null)
            (status, code) = (RawReferenceStatus.Missing, CadDiagnosticCode.MissingReference);
        else if (block is not null && (block.Flags & (BlockTypeFlags.XRef | BlockTypeFlags.XRefOverlay | BlockTypeFlags.XRefDependent)) != 0)
            (status, code) = (RawReferenceStatus.External, CadDiagnosticCode.ExternalReference);
        else if (block is not null && !string.IsNullOrEmpty(block.BlockEntity?.XRefPath) &&
            (members[block].Count == 0 || dxf is not null &&
                (!blockSources.TryGetValue(block, out var blockSource) || incompleteBlockSources.Contains(blockSource))))
            (status, code, id) = (RawReferenceStatus.Ambiguous, CadDiagnosticCode.AmbiguousReference, null);
        else if (insert && block is { } target && (target.IsDynamic || target.Layout is not null || pictures.Contains(target)))
            (status, code) = (RawReferenceStatus.Unsupported, CadDiagnosticCode.UnsupportedBlock);
        else
            return new(RawReferenceStatus.Resolved, id, name, Handle(block?.Handle));

        Report(code, CadImpact.ReferenceUnresolved, scope,
            $"The CAD block reference has status {status}.", origin);
        return new(status, id, name, Handle(block?.Handle));
    }

    private readonly HashSet<DxfRecord> incompleteBlockSources = [];
    private Dictionary<string, int>? blockNameCounts;
    private Dictionary<string, int> sourceBlockNameCounts => blockNameCounts ??= dxf!.Blocks.Where(item => item.Name is not null)
        .GroupBy(item => item.Name!, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

    private RawLineTypeUse LineTypeUse(LineType? lineType, double scale)
    {
        string? name = budget.Text(lineType?.Name);
        if (name is null)
            return new(RawLineTypeMode.Unresolved, null, null, scale);
        var mode = name.Equals("ByLayer", StringComparison.OrdinalIgnoreCase) ? RawLineTypeMode.ByLayer
            : name.Equals("ByBlock", StringComparison.OrdinalIgnoreCase) ? RawLineTypeMode.ByBlock : RawLineTypeMode.Explicit;
        return new(mode, lineTypes.TryGetValue(lineType!, out var id) ? id : null, name, scale);
    }

    private RawOrigin ReaderOrigin(CadObject item) =>
        new(budget.Text(item.ObjectName)!, Handle(item.Handle), Handle(item.Owner?.Handle));

    private static RawField<ulong> Handle(ulong? handle) => handle is > 0 ? RawField<ulong>.Read(handle.Value) : default;

    private ImmutableArray<TOut> Collect<TIn, TOut>(IEnumerable<TIn> source, Func<TIn, TOut> map, long size = 0)
    {
        var result = ImmutableArray.CreateBuilder<TOut>();
        foreach (var item in source)
        {
            Check(size);
            result.Add(map(item));
        }
        return result.ToImmutable();
    }

    private void Check(long bytes = 0)
    {
        token.ThrowIfCancellationRequested();
        budget.Charge(1, bytes);
    }

    private void Report(CadDiagnosticCode code, CadImpact impact, CadDiagnosticScope scope, string description,
        RawOrigin? origin = null, RawLocation? location = null, bool loss = true,
        CadDiagnosticSeverity severity = CadDiagnosticSeverity.Warning)
    {
        if (impact == CadImpact.GeometryUnavailable && scope.Entity is { } entity)
            unavailable.Add(entity);
        log.Add(new(code, severity, code is CadDiagnosticCode.MissingReference or CadDiagnosticCode.AmbiguousReference
            or CadDiagnosticCode.ExternalReference or CadDiagnosticCode.CyclicReference or CadDiagnosticCode.UnresolvedClip
            or CadDiagnosticCode.UnsupportedBlock ? CadReadStep.References : CadReadStep.Extraction,
            impact, scope, description, origin, location), loss);
    }

    private static RawPoint Pt(XYZ p) => new(p.X, p.Y, p.Z);
    private static RawVector Vec(XYZ p) => new(p.X, p.Y, p.Z);
    private static RawPlanePoint XY(XY p) => new(p.X, p.Y);

    private static RawLocation? Location(Entity entity) => entity switch
    {
        Line line => new(Pt(line.StartPoint), RawFrame.Owner),
        Circle circle => new(Pt(circle.Center), RawFrame.Object),
        Ellipse ellipse => new(Pt(ellipse.Center), RawFrame.Owner),
        Insert insert => new(Pt(insert.InsertPoint), RawFrame.Object),
        Dimension dim => new(Pt(dim.DefinitionPoint), RawFrame.Owner),
        Point point => new(Pt(point.Location), RawFrame.Owner),
        TextEntity text => new(Pt(text.InsertPoint), RawFrame.Object),
        MText text => new(Pt(text.InsertPoint), RawFrame.Owner),
        Ray ray => new(Pt(ray.StartPoint), RawFrame.Owner),
        XLine xline => new(Pt(xline.FirstPoint), RawFrame.Owner),
        Face3D face => new(Pt(face.FirstCorner), RawFrame.Owner),
        Solid solid => new(Pt(solid.FirstCorner), RawFrame.Object),
        MLine multiline => new(Pt(multiline.StartPoint), RawFrame.Owner),
        Leader { Vertices.Count: > 0 } leader => new(Pt(leader.Vertices[0]), RawFrame.Owner),
        Viewport viewport => new(Pt(viewport.Center), RawFrame.Owner),
        _ => null,
    };
}
