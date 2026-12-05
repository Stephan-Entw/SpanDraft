using System.Collections.Immutable;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.Objects;
using CSMath;

namespace SpanDraft.Import.Reader;

internal sealed partial class CadExtraction
{
    private RawGeometry Geometry(EntityEntry item, DxfRecord? source, CadDiagnosticScope scope, RawOrigin origin) =>
        item.Entity switch
        {
            Line line => new RawLine(Pt(line.StartPoint), Pt(line.EndPoint), Vec(line.Normal), line.Thickness),
            Arc when source is not null => SourceArc(source),
            Arc arc => new RawArc(Pt(arc.Center), arc.Radius, new(arc.StartAngle), new(arc.EndAngle), Vec(arc.Normal), arc.Thickness),
            Circle circle => new RawCircle(Pt(circle.Center), circle.Radius, Vec(circle.Normal), circle.Thickness),
            Ellipse ellipse => new RawEllipse(Pt(ellipse.Center), Vec(ellipse.MajorAxisEndPoint), ellipse.RadiusRatio,
                ellipse.StartParameter, ellipse.EndParameter, Vec(ellipse.Normal),
                dxf is null ? default : RawField<double>.Read(ellipse.Thickness)),
            LwPolyline poly => Lightweight(poly),
            Polyline2D poly => Historical(poly, source, scope, origin, RawPolylineKind.TwoDimensional),
            Polyline3D poly => Historical(poly, source, scope, origin, RawPolylineKind.ThreeDimensional),
            PolyfaceMesh mesh => Historical(mesh, source, scope, origin, RawPolylineKind.PolyfaceMesh) with
            {
                Faces = Collect(mesh.Faces, face => new RawFace(ReaderOrigin(face), face.Index1, face.Index2, face.Index3, face.Index4), 16),
            },
            PolygonMesh mesh => Historical(mesh, source, scope, origin, RawPolylineKind.PolygonMesh) with
            {
                PolygonMesh = new(mesh.MVertexCount, mesh.NVertexCount, mesh.MSmoothSurfaceDensity, mesh.NSmoothSurfaceDensity),
            },
            Spline spline => Spline(spline, source, scope, origin),
            Insert insert => Insertion(insert, source, scope, origin),
            Dimension dim => Dimensions(dim, source, scope, origin),
            Hatch hatch => Hatching(hatch, scope, origin),
            AttributeBase attribute => new RawAttribute(budget.Text(attribute.Tag), budget.Text(attribute.Value), (int)attribute.Flags,
                attribute.IsLocked, Pt(attribute.InsertPoint), Pt(attribute.AlignmentPoint), Vec(attribute.Normal),
                new(attribute.Rotation), budget.Text((attribute as AttributeDefinition)?.Prompt), budget.Text(attribute.MText?.Value)),
            Viewport viewport => new RawViewport(Collect(viewport.FrozenLayers.Where(layers.ContainsKey), layer => layers[layer], sizeof(int))),
            Solid => new RawUnsupported(origin.SourceType)
            {
                IdentifiedSolid = dxf is null ? item.Entity.Handle != 0 : source is not null,
            },
            _ => new RawUnsupported(origin.SourceType),
        };

    // ACadSharp 3.8.60 loses centre, thickness and normal of a pre-R13 DXF ARC, so none of its values are used for
    // a bound DXF record. The caller has refused unusable groups and, from R13 on, wrong subclass markers.
    private static RawArc SourceArc(DxfRecord source)
    {
        RawAngle Degrees(int code) => new(source.SourceNumber(code) * (Math.PI / 180));
        return new(new(source.SourceNumber(10), source.SourceNumber(20), source.SourceNumber(30)), source.SourceNumber(40),
            Degrees(50), Degrees(51),
            new(source.SourceNumber(210), source.SourceNumber(220), source.SourceNumber(230, 1)), source.SourceNumber(39))
        {
            DxfDegrees = (source.SourceNumber(50), source.SourceNumber(51)),
        };
    }

    private static int? RepeatedGeometryIssue(Entity entity, DxfRecord? source)
    {
        if (source is null)
            return null;
        return entity switch
        {
            LwPolyline poly => source.RepeatedGeometry?.Check(poly.Vertices.Count),
            Spline spline => source.RepeatedGeometry?.Check(spline.ControlPoints.Count, spline.Knots.Count,
                spline.FitPoints.Count, spline.Weights.Count),
            IPolyline when source.Type == "POLYLINE" => HistoricalVertexIssue(source),
            _ => null,
        };
    }

    private static int? HistoricalVertexIssue(DxfRecord source)
    {
        int flags = source.Flags.GetValueOrDefault();
        foreach (var vertex in source.Children)
        {
            if (vertex.InvalidGroup is { } invalid)
                return invalid;
            // A polyface face record uses indices. Its coordinate fields are unused.
            if ((flags & 64) != 0 && (vertex.Flags.GetValueOrDefault() & 192) == 128)
                continue;
            if (!vertex.HasGroup(10))
                return 10;
            if (!vertex.HasGroup(20))
                return 20;
            if (((flags & (8 | 16 | 64)) != 0 || (vertex.Flags.GetValueOrDefault() & (32 | 64)) != 0) &&
                !vertex.HasGroup(30))
                return 30;
        }
        return null;
    }

    private RawPolyline Lightweight(LwPolyline poly) =>
        new(RawPolylineKind.Lightweight, RawFrame.Object, (int)poly.Flags, RawField<double>.Read(poly.Elevation),
            RawField<RawVector>.Read(Vec(poly.Normal)), RawField<double>.Read(poly.Thickness), default, default,
            RawField<double>.Read(poly.ConstantWidth), default, Collect(poly.Vertices, vertex => new RawVertex(
                new(vertex.Location.X, vertex.Location.Y, 0), null, (int)vertex.Flags,
                RawField<int>.Read(vertex.Id), RawField<double>.Read(vertex.Bulge), RawField<double>.Read(vertex.StartWidth),
                RawField<double>.Read(vertex.EndWidth), default), 48), [], null);

    private RawPolyline Historical<T>(Polyline<T> poly, DxfRecord? source, CadDiagnosticScope scope,
        RawOrigin origin, RawPolylineKind kind) where T : Vertex
    {
        int flags = source?.Flags ?? (int)poly.Flags;
        RawPolylineKind originalKind = (flags & 64) != 0 ? RawPolylineKind.PolyfaceMesh
            : (flags & 16) != 0 ? RawPolylineKind.PolygonMesh
            : (flags & 8) != 0 ? RawPolylineKind.ThreeDimensional : kind;
        var vertices = Collect(poly.Vertices, vertex => vertex, IntPtr.Size);
        var order = source is null ? null : BindVertices(vertices, source);
        bool reliable = dxf is null || order is not null;
        if (!reliable)
            Report(CadDiagnosticCode.SourceInventoryMismatch, CadImpact.GeometryUnavailable, scope with { Field = "Vertices" },
                "The decoded POLYLINE vertices cannot be placed in a uniquely established source order.", origin);
        if (originalKind != kind)
            Report(CadDiagnosticCode.FieldUnavailable, CadImpact.GeometryUnavailable, scope with { Field = "Polyline variant" },
                "The reader did not expose the original POLYLINE variant's full data.", origin);

        var rawVertices = order is null ? Collect(vertices, vertex => Vertex(vertex, null), 48)
            : Collect(order, pair => Vertex(pair.Vertex, pair.Source), 48);
        bool isTwoDimensional = originalKind == RawPolylineKind.TwoDimensional;
        bool hasPlaneFields = isTwoDimensional || dxf is not null;
        return new(originalKind, isTwoDimensional ? RawFrame.Object : RawFrame.Owner, flags,
            hasPlaneFields ? RawField<double>.Read(poly.Elevation) : default,
            hasPlaneFields ? RawField<RawVector>.Read(Vec(poly.Normal)) : default,
            hasPlaneFields ? RawField<double>.Read(poly.Thickness) : default,
            isTwoDimensional ? RawField<double>.Read(poly.StartWidth) : default,
            isTwoDimensional ? RawField<double>.Read(poly.EndWidth) : default, default,
            RawField<int>.Read((int)poly.SmoothSurface), rawVertices, [], null, reliable);
    }

    private List<(T Vertex, DxfRecord Source)>? BindVertices<T>(ImmutableArray<T> vertices, DxfRecord source) where T : Vertex
    {
        var sourceVertices = source.Children.Where(vertex =>
            (source.Flags.GetValueOrDefault() & 64) == 0 || (vertex.Flags.GetValueOrDefault() & 192) != 128).ToArray();
        if (sourceVertices.Length != vertices.Length || sourceVertices.Any(vertex => vertex.InvalidGroup is not null))
            return null;

        var byHandle = new Dictionary<ulong, T>();
        foreach (var vertex in vertices)
            if (vertex.Handle > 0 && !byHandle.TryAdd(vertex.Handle, vertex))
                return null;
        var anchored = new HashSet<ulong>();
        foreach (var record in sourceVertices)
            if (record.Handle is > 0 && (!UniqueHandle(record.Handle.Value) ||
                !byHandle.ContainsKey(record.Handle.Value) || !anchored.Add(record.Handle.Value)))
                return null;

        if (anchored.Count != 0 && anchored.Count != vertices.Length && dxf?.Legacy != true)
            return null;

        // The R12 reader adds handleless vertices directly in input order and appends the handled vertices separately.
        var remaining = vertices.Where(vertex => !anchored.Contains(vertex.Handle)).GetEnumerator();
        using (remaining)
        {
            var ordered = new List<(T, DxfRecord)>(vertices.Length);
            foreach (var record in sourceVertices)
            {
                if (record.Handle is > 0)
                    ordered.Add((byHandle[record.Handle.Value], record));
                else if (remaining.MoveNext())
                    ordered.Add((remaining.Current, record));
                else
                    return null;
            }
            return ordered;
        }
    }

    private RawVertex Vertex(Vertex vertex, DxfRecord? source) =>
        new(Pt(vertex.Location), source?.Origin(source.Handle is > 0 && UniqueHandle(source.Handle.Value)) ?? ReaderOrigin(vertex),
            source?.Flags ?? (int)vertex.Flags, vertex.Id == 0 ? default : RawField<int>.Read(vertex.Id),
            RawField<double>.Read(vertex.Bulge), RawField<double>.Read(vertex.StartWidth), RawField<double>.Read(vertex.EndWidth),
            RawField<RawAngle>.Read(new(vertex.CurveTangent)));

    private RawSpline Spline(Spline spline, DxfRecord? source, CadDiagnosticScope scope, RawOrigin origin)
    {
        var weights = Collect(spline.Weights, value => value, sizeof(double));
        bool isDwg = encoding == CadEncoding.Dwg;
        bool fitScenario = isDwg && spline.FitPoints.Count != 0 && spline.ControlPoints.Count == 0;
        bool controlScenario = isDwg && spline.ControlPoints.Count != 0 && spline.FitPoints.Count == 0;
        bool hasDwgSecondaryFlags = isDwg && string.CompareOrdinal(dwgVersion, "AC1027") >= 0;
        RawField<ImmutableArray<double>> weightField = weights.Length > 0
            ? (isDwg || source?.HasGroup(41) == true
                ? RawField<ImmutableArray<double>>.Stored(weights) : RawField<ImmutableArray<double>>.Read(weights))
            : default;
        if (source?.RepeatedGeometry is not null && weights.IsEmpty && spline.ControlPoints.Count != 0)
            weightField = RawField<ImmutableArray<double>>.Default(Collect(Enumerable.Repeat(1d, spline.ControlPoints.Count),
                value => value, sizeof(double)));
        else if (spline.Flags.HasFlag(SplineFlags.Rational) && weights.Length != spline.ControlPoints.Count)
        {
            weightField = new(RawPresence.Unavailable, weights);
            Report(CadDiagnosticCode.FieldUnavailable, CadImpact.GeometryUnavailable, scope with { Field = "Weights" },
                "The decoded rational spline weights do not match its control points.", origin);
        }

        return new(spline.Degree, source?.Flags is { } flags ? RawField<int>.Stored(flags) : RawField<int>.Read((int)spline.Flags),
            hasDwgSecondaryFlags ? RawField<int>.Stored((int)spline.Flags1) : isDwg ? RawField<int>.Read((int)spline.Flags1) : default,
            hasDwgSecondaryFlags ? RawField<int>.Stored((int)spline.KnotParametrization) : controlScenario
                ? RawField<int>.Default((int)KnotParametrization.Custom) : default,
            VectorField(spline.Normal, 210, false, "Normal"), Collect(spline.ControlPoints, Pt, 24),
            Collect(spline.FitPoints, Pt, 24), Collect(spline.Knots, value => value, sizeof(double)), weightField,
            VectorField(spline.StartTangent, 12, fitScenario, "StartTangent"),
            VectorField(spline.EndTangent, 13, fitScenario, "EndTangent"),
            Scalar(spline.KnotTolerance, 42, controlScenario), Scalar(spline.ControlPointTolerance, 43, controlScenario),
            Scalar(spline.FitTolerance, 44, fitScenario));

        RawField<double> Scalar(double value, int group, bool dwgStored) =>
            dwgStored || source?.HasGroup(group) == true ? RawField<double>.Stored(value)
                : !isDwg && source is null ? RawField<double>.Read(value) : default;

        RawField<RawVector> VectorField(XYZ value, int group, bool dwgStored, string name)
        {
            if (dwgStored)
                return RawField<RawVector>.Stored(Vec(value));
            if (source is null)
                return isDwg ? default : RawField<RawVector>.Read(Vec(value));
            bool x = source.HasGroup(group), y = source.HasGroup(group + 10), z = source.HasGroup(group + 20);
            if (x && y && z)
                return RawField<RawVector>.Stored(Vec(value));
            if (!x && !y && !z)
                return default;
            Report(CadDiagnosticCode.FieldUnavailable, CadImpact.GeometryUnavailable, scope with { Field = name },
                "The spline vector is missing one or more source components.", origin);
            return new(RawPresence.Unavailable, Vec(value));
        }
    }

    private RawInsert Insertion(Insert insert, DxfRecord? source, CadDiagnosticScope scope, RawOrigin origin)
    {
        var reference = Reference(insert.Block, source?.Name, scope, origin, true);
        var attributes = insertAttributes[insert];
        if (source is not null && source.Children.Count != attributes.Count)
            Report(CadDiagnosticCode.SourceInventoryMismatch, CadImpact.OptionalInformation, scope with { Field = "Attributes" },
                "The INSERT attribute inventory differs from the source.", origin);
        var dependencies = ImmutableArray.CreateBuilder<RawClipDependency>();
        var decoded = new RawInsert(reference, Pt(insert.InsertPoint), new(insert.Rotation),
            new(insert.XScale, insert.YScale, insert.ZScale), Vec(insert.Normal), insert.RowCount, insert.ColumnCount,
            insert.RowSpacing, insert.ColumnSpacing, Collect(attributes, attribute => index[attribute].Id, sizeof(int)),
            Clipping(insert, source, scope, origin, dependencies))
        {
            ClipDependencies = dependencies.ToImmutable(),
        };
        // ACadSharp 3.8.60 keeps or drops the placement groups of a pre-R13 DXF INSERT depending on their order, so a
        // bound record places it alone. The caller has refused unusable records.
        return source is not null && PlacedFromSource(source) ? source.PlaceInsert(decoded) : decoded;
    }

    private RawField<RawClip> Clipping(Insert insert, DxfRecord? source, CadDiagnosticScope scope, RawOrigin origin,
        ImmutableArray<RawClipDependency>.Builder dependencies)
    {
        const string filterKey = "ACAD_FILTER";
        const string spatialKey = "SPATIAL";
        var extension = insert.XDictionary;
        var filter = insert.SpatialFilter;
        DxfRecord? clip = null;
        if (dxf is not null && source is not null)
        {
            if (source.ExtensionDictionary.Presence == RawPresence.Unavailable)
            {
                Record(RawClipRole.ExtensionDictionary, origin.Handle, source.ExtensionDictionary, RawReferenceStatus.Ambiguous);
                return Unresolved("The INSERT extension dictionary declaration is malformed.");
            }
            if (source.ExtensionDictionary.HasValue)
            {
                if (!SourceTarget(RawClipRole.ExtensionDictionary, source.ExtensionDictionary.Value, source.Handle,
                    "DICTIONARY", extension?.Handle, out var declaredExtension))
                    return Unresolved("The declared INSERT extension dictionary could not be verified.");
                if (declaredExtension.DictionaryEntries?.TryGetValue(filterKey, out ulong filterHandle) == true)
                {
                    if (!SourceTarget(RawClipRole.FilterDictionary, filterHandle, declaredExtension.Handle, "DICTIONARY",
                        extension!.TryGetEntry<CadDictionary>(filterKey, out var decodedFilter) ? decodedFilter.Handle : null,
                        out var declaredFilter))
                        return Unresolved("The declared ACAD_FILTER target is missing, ambiguous or has an invalid type.");
                    if (declaredFilter.DictionaryEntries?.TryGetValue(spatialKey, out ulong clipHandle) != true)
                    {
                        Record(RawClipRole.SpatialFilter, StoredHandle(declaredFilter.Handle), default, RawReferenceStatus.Missing);
                        return Unresolved("The declared ACAD_FILTER dictionary has no verifiable SPATIAL entry.");
                    }
                    if (!SourceTarget(RawClipRole.SpatialFilter, clipHandle, declaredFilter.Handle, "SPATIAL_FILTER",
                        filter?.Handle, out clip))
                        return Unresolved("The declared SPATIAL target is missing, ambiguous or has an invalid type.");
                }
            }
            if (clip is null && (extension is not null && !source.ExtensionDictionary.HasValue || filter is not null))
                return Unresolved("The decoded INSERT clipping dependencies disagree with the source record.");
        }
        if (dwg is not null)
        {
            var declaration = dwg.InsertExtension(insert.Handle);
            RawReferenceStatus resolution = declaration.Presence == RawPresence.Unavailable ? RawReferenceStatus.Ambiguous :
                declaration.HasValue && extension is null
                    ? document.TryGetCadObject<CadObject>(declaration.Value, out var actual) && actual is not CadDictionary
                        ? RawReferenceStatus.Unsupported : RawReferenceStatus.Missing :
                declaration.HasValue != (extension is not null) || declaration.HasValue && declaration.Value != extension!.Handle
                    ? RawReferenceStatus.Ambiguous : RawReferenceStatus.Resolved;
            if (declaration.Presence != RawPresence.Missing || resolution != RawReferenceStatus.Resolved)
                Record(RawClipRole.ExtensionDictionary, origin.Handle, declaration, resolution);
            if (resolution != RawReferenceStatus.Resolved)
                return Unresolved("The DWG INSERT extension dictionary declaration could not be tied to the decoded object.");
            if (extension is not null)
            {
                if (!extension.TryGetEntry<NonGraphicalObject>(filterKey, out var filterEntry))
                {
                    // Its original key can have been replaced with the target object's name by the builder.
                    Record(RawClipRole.FilterDictionary, declaration, RawField<ulong>.Unavailable, RawReferenceStatus.Ambiguous);
                    return Unresolved("The stored keys of this DWG INSERT extension dictionary cannot establish that clipping is absent.");
                }
                var nativeFilter = RawField<ulong>.Read(filterEntry.Handle);
                Record(RawClipRole.FilterDictionary, declaration, nativeFilter,
                    filterEntry is CadDictionary ? RawReferenceStatus.Resolved : RawReferenceStatus.Unsupported);
                if (filterEntry is not CadDictionary filterDictionary)
                    return Unresolved("The decoded ACAD_FILTER entry is not a dictionary.");
                if (!filterDictionary.TryGetEntry<NonGraphicalObject>(spatialKey, out var spatial))
                {
                    Record(RawClipRole.SpatialFilter, nativeFilter, RawField<ulong>.Unavailable, RawReferenceStatus.Ambiguous);
                    return Unresolved("The decoded ACAD_FILTER entry has no resolved spatial filter.");
                }
                Record(RawClipRole.SpatialFilter, nativeFilter, RawField<ulong>.Read(spatial.Handle),
                    filter is null ? RawReferenceStatus.Unsupported : RawReferenceStatus.Resolved);
                if (filter is null)
                    return Unresolved("The decoded SPATIAL target has an invalid type.");
            }
        }
        if (filter is null)
            return default;

        var front = filter.ClipFrontPlane ? RawField<double>.Read(filter.FrontDistance) : default;
        var inverse = RawField<ImmutableArray<double>>.Unavailable;
        var boundary = RawField<ImmutableArray<double>>.Unavailable;
        if (dxf is null)
        {
            inverse = RawField<ImmutableArray<double>>.Read(Matrix(filter.InverseInsertTransform));
            boundary = RawField<ImmutableArray<double>>.Read(Matrix(filter.InsertTransform));
        }
        else if (clip is { InvalidGroup: null } && clip.ClipMatrixGroups.Count == (filter.ClipFrontPlane ? 25 : 24))
        {
            int start = filter.ClipFrontPlane ? 1 : 0;
            if (start == 1)
                front = RawField<double>.Stored(clip.ClipMatrixGroups[0]);
            inverse = RawField<ImmutableArray<double>>.Stored([.. clip.ClipMatrixGroups.Skip(start).Take(12)]);
            boundary = RawField<ImmutableArray<double>>.Stored([.. clip.ClipMatrixGroups.Skip(start + 12)]);
        }

        var inversion = RawField<bool>.Unavailable;
        var inverted = ImmutableArray.CreateBuilder<RawPoint>();
        var comparison = ImmutableArray.CreateBuilder<RawPoint>();
        if (filter.XDictionary is { } dictionary && dictionary.TryGetEntry("ACAD_XREC_ROUNDTRIP", out XRecord roundtrip))
        {
            ImmutableArray<RawPoint>.Builder? destination = null;
            foreach (var tag in roundtrip.Entries)
            {
                if (tag.Code == 102)
                {
                    if (tag.Value is "ACAD_INVERTEDCLIP_ROUNDTRIP")
                        inversion = RawField<bool>.Read(true);
                    destination = tag.Value switch
                    {
                        "ACAD_INVERTEDCLIP_ROUNDTRIP" => inverted,
                        "ACAD_INVERTEDCLIP_ROUNDTRIP_COMPARE" => comparison,
                        _ => null,
                    };
                }
                else if (destination is not null && tag.Code == 10 && tag.Value is XYZ point)
                {
                    Check(24);
                    destination.Add(Pt(point));
                }
            }
        }

        // A regular boundary and default matrices cannot establish whether the producer hid other clipping data.
        Report(CadDiagnosticCode.UnresolvedClip, CadImpact.ReferenceUnresolved, scope with { Field = "Clip" },
            "The clipping parameters are preserved where available. Effective clipping could not be verified.", origin);
        return RawField<RawClip>.Read(new(Collect(filter.BoundaryPoints, XY, 16), Pt(filter.Origin), Vec(filter.Normal),
            filter.DisplayBoundary, filter.ClipFrontPlane, filter.ClipBackPlane, front,
            filter.ClipBackPlane ? RawField<double>.Read(filter.BackDistance) : default, inverse, boundary, inversion,
            inverted.ToImmutable(), comparison.ToImmutable()));

        bool SourceTarget(RawClipRole role, ulong handle, ulong? owner, string type, ulong? decodedHandle, out DxfRecord target)
        {
            target = null!;
            dxf!.Objects.TryGetValue(handle, out var record);
            RawReferenceStatus status = record is null ? RawReferenceStatus.Missing :
                record.Type != type ? RawReferenceStatus.Unsupported :
                !UniqueHandle(handle) || owner is null or 0 || record.Owner != owner ||
                    decodedHandle != handle || record.InvalidDictionary || record.InvalidGroup is 5 or 105 or 330
                    ? RawReferenceStatus.Ambiguous : RawReferenceStatus.Resolved;
            Record(role, StoredHandle(owner), RawField<ulong>.Stored(handle), status);
            target = record!;
            return status == RawReferenceStatus.Resolved;
        }

        static RawField<ulong> StoredHandle(ulong? handle) => handle.HasValue ? RawField<ulong>.Stored(handle.Value) : default;

        void Record(RawClipRole role, RawField<ulong> owner, RawField<ulong> target, RawReferenceStatus status)
        {
            Check(96);
            dependencies.Add(new(role, owner, target, status));
        }

        RawField<RawClip> Unresolved(string description)
        {
            Report(CadDiagnosticCode.UnresolvedClip, CadImpact.ReferenceUnresolved, scope with { Field = "Clip" },
                description, origin);
            return RawField<RawClip>.Unavailable;
        }
    }

    private void ReportOpaqueNamedObjects()
    {
        if (document.RootDictionary is not { } root)
            return;
        var seen = new HashSet<CadDictionary>(ReferenceEqualityComparer.Instance) { root };
        var pending = new Queue<CadDictionary>();
        pending.Enqueue(root);
        while (pending.TryDequeue(out var dictionary))
        {
            Check();
            foreach (var item in dictionary)
            {
                Check(48);
                if (item is CadDictionary child && seen.Add(child))
                    pending.Enqueue(child);
                else if (item is ProxyObject)
                    Report(CadDiagnosticCode.UnverifiedObjectDependency, CadImpact.ContourCompletenessUncertain, default,
                        "A named DWG proxy object has no verified dependency payload.", ReaderOrigin(item));
            }
        }
    }

    private static ImmutableArray<double> Matrix(Matrix4 matrix) =>
        [matrix[0, 0], matrix[0, 1], matrix[0, 2], matrix[0, 3], matrix[1, 0], matrix[1, 1],
         matrix[1, 2], matrix[1, 3], matrix[2, 0], matrix[2, 1], matrix[2, 2], matrix[2, 3]];

    private RawDimension Dimensions(Dimension dimension, DxfRecord? source, CadDiagnosticScope scope, RawOrigin origin)
    {
        var points = ImmutableArray.CreateBuilder<RawDimensionPoint>();
        var rotation = default(RawField<RawAngle>);
        var extension = default(RawField<RawAngle>);
        var start = default(RawField<RawAngle>);
        var end = default(RawField<RawAngle>);
        var leader = default(RawField<double>);
        RawDimensionKind kind;
        switch (dimension)
        {
            case DimensionLinear linear:
                kind = RawDimensionKind.Linear;
                rotation = RawField<RawAngle>.Read(new(linear.Rotation));
                AddAligned(linear);
                break;
            case DimensionAligned aligned:
                kind = RawDimensionKind.Aligned;
                AddAligned(aligned);
                break;
            case DimensionAngular2Line angular:
                kind = RawDimensionKind.AngularTwoLine;
                Add(RawDimensionPointRole.First, angular.FirstPoint);
                Add(RawDimensionPointRole.Second, angular.SecondPoint);
                Add(RawDimensionPointRole.Vertex, angular.AngleVertex);
                Add(RawDimensionPointRole.DimensionArc, angular.DimensionArc, RawFrame.Object);
                break;
            case DimensionAngular3Pt angular:
                kind = RawDimensionKind.AngularThreePoint;
                Add(RawDimensionPointRole.First, angular.FirstPoint);
                Add(RawDimensionPointRole.Second, angular.SecondPoint);
                Add(RawDimensionPointRole.Vertex, angular.AngleVertex);
                break;
            case DimensionRadius radius:
                kind = RawDimensionKind.Radius;
                Add(RawDimensionPointRole.Vertex, radius.AngleVertex);
                leader = RawField<double>.Read(radius.LeaderLength);
                break;
            case DimensionDiameter diameter:
                kind = RawDimensionKind.Diameter;
                Add(RawDimensionPointRole.Vertex, diameter.AngleVertex);
                leader = RawField<double>.Read(diameter.LeaderLength);
                break;
            case DimensionOrdinate ordinate:
                kind = RawDimensionKind.Ordinate;
                Add(RawDimensionPointRole.Feature, ordinate.FeatureLocation);
                Add(RawDimensionPointRole.LeaderEndpoint, ordinate.LeaderEndpoint);
                break;
            case DimensionArc arc:
                kind = RawDimensionKind.ArcLength;
                Add(RawDimensionPointRole.First, arc.FirstPoint);
                Add(RawDimensionPointRole.Second, arc.SecondPoint);
                Add(RawDimensionPointRole.Center, arc.Center);
                if (arc.HasLeader)
                {
                    Add(RawDimensionPointRole.LeaderFirst, arc.LeaderPoint1, RawFrame.Unknown);
                    Add(RawDimensionPointRole.LeaderSecond, arc.LeaderPoint2, RawFrame.Unknown);
                }
                start = RawField<RawAngle>.Read(new(arc.StartAngle, RawAngleUnit.Unknown));
                end = RawField<RawAngle>.Read(new(arc.EndAngle, RawAngleUnit.Unknown));
                break;
            default:
                kind = RawDimensionKind.Unknown;
                break;
        }

        var measurement = source?.Measurement ?? (IsModernDwg ? RawField<double>.Unavailable : default);
        if (measurement.Presence == RawPresence.Unavailable || dxf is not null && source is null)
            Report(CadDiagnosticCode.FieldUnavailable, CadImpact.OptionalInformation, scope with { Field = "StoredMeasurement" },
                "A stored dimension measurement could not be established.", origin);
        var style = dimension.GetActiveDimensionStyle();
        var rawStyle = new RawDimensionStyle(budget.Text(dimension.Style?.Name),
            RawField<double>.Read(style.LinearScaleFactor), RawField<double>.Read(style.ScaleFactor),
            RawField<int>.Read((int)style.LinearUnitFormat), RawField<double>.Read(style.Rounding),
            RawField<double>.Read(style.AlternateUnitScaleFactor), dimension.HasStyleOverride);
        var text = source?.DimensionText ?? (dimension.Text is { } value ? RawField<string>.Read(budget.Text(value)!) : default);
        if (text.Presence == RawPresence.Unavailable)
        {
            if (dimension.Text is { } readerText)
                text = RawField<string>.Read(budget.Text(readerText)!);
            Report(CadDiagnosticCode.FieldUnavailable, CadImpact.OptionalInformation, scope with { Field = "TextOverride" },
                "The source dimension text could not be decoded unambiguously.", origin);
        }
        var picture = dimension.Block is not null || source?.Name is { Length: > 0 }
            ? Reference(dimension.Block, source?.Name, scope with { Field = "Picture" }, origin, false) : null;
        return new(kind, (int)dimension.Flags, Pt(dimension.DefinitionPoint), Pt(dimension.TextMiddlePoint),
            Pt(dimension.InsertionPoint), Vec(dimension.Normal), points.ToImmutable(), text, measurement, rawStyle,
            picture, rotation, extension, new(dimension.TextRotation), new(dimension.HorizontalDirection),
            start, end, leader);

        void Add(RawDimensionPointRole role, XYZ point, RawFrame frame = RawFrame.Owner) =>
            points.Add(new(role, new(Pt(point), frame)));

        void AddAligned(DimensionAligned aligned)
        {
            // ACadSharp 3.8.60 resolves the extension points of a pre-R13 linear dimension in the wrong subclass and drops them.
            Add(RawDimensionPointRole.First, aligned is DimensionLinear ? LegacyPoint(source, 13, aligned.FirstPoint) : aligned.FirstPoint);
            Add(RawDimensionPointRole.Second, aligned is DimensionLinear ? LegacyPoint(source, 14, aligned.SecondPoint) : aligned.SecondPoint);
            extension = RawField<RawAngle>.Read(new(aligned.ExtLineRotation, dxf is null ? RawAngleUnit.Radians : RawAngleUnit.Degrees));
        }
    }

    private static XYZ LegacyPoint(DxfRecord? source, int group, XYZ point)
    {
        if (source is null)
            return point;
        if (source.TrySourceNumber(group, out double x)) point.X = x;
        if (source.TrySourceNumber(group + 10, out double y)) point.Y = y;
        if (source.TrySourceNumber(group + 20, out double z)) point.Z = z;
        return point;
    }

    private RawHatch Hatching(Hatch hatch, CadDiagnosticScope scope, RawOrigin origin) =>
        new(hatch.Elevation, Vec(hatch.Normal), hatch.IsAssociative, hatch.IsSolid, (int)hatch.Style,
            Collect(hatch.Paths, path =>
            {
                var references = Collect(path.Entities.Where(index.ContainsKey), entity => index[entity].Id, sizeof(int));
                if (hatch.IsAssociative && references.IsEmpty || references.Length != path.Entities.Count)
                    Report(CadDiagnosticCode.FieldUnavailable, CadImpact.OptionalInformation, scope with { Field = "Hatch.Sources" },
                        "Some or all associative HATCH source entities could not be identified.", origin);
                return new RawHatchPath((int)path.Flags, Collect(path.Edges, Edge, 48), references);
            }));

    private RawHatchEdge Edge(Hatch.BoundaryPath.Edge edge) => edge switch
    {
        Hatch.BoundaryPath.Line line => new RawHatchLine(XY(line.Start), XY(line.End)),
        Hatch.BoundaryPath.Arc arc => new RawHatchArc(XY(arc.Center), arc.Radius, new(arc.StartAngle), new(arc.EndAngle), arc.CounterClockWise),
        Hatch.BoundaryPath.Ellipse ellipse => new RawHatchEllipse(XY(ellipse.Center), XY(ellipse.MajorAxisEndPoint),
            ellipse.RadiusRatio, new(ellipse.StartAngle), new(ellipse.EndAngle), ellipse.CounterClockWise),
        Hatch.BoundaryPath.Polyline poly => new RawHatchPolyline(poly.IsClosed,
            Collect(poly.Vertices, vertex => new RawHatchVertex(new(vertex.X, vertex.Y), vertex.Z), 24)),
        Hatch.BoundaryPath.Spline spline => new RawHatchSpline(spline.Degree, spline.IsPeriodic, spline.IsRational,
            Collect(spline.ControlPoints, point => new RawPlanePoint(point.X, point.Y), 16),
            Collect(spline.Knots, value => value, sizeof(double)),
            spline.IsRational ? Collect(spline.Weights, value => value, sizeof(double)) : [],
            Collect(spline.FitPoints, XY, 16), RawField<RawPlanePoint>.Read(XY(spline.StartTangent)),
            RawField<RawPlanePoint>.Read(XY(spline.EndTangent))),
        _ => new RawHatchUnknownEdge(budget.Text(edge.GetType().Name)!),
    };
}
