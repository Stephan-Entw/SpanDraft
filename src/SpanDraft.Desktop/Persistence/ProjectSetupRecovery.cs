using System.Text.Json;
using System.Text.Json.Serialization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.Persistence;

public sealed record SetupRecoveryEnvelope
{
    public required int RecoveryVersion { get; init; }
    public required DateTimeOffset WrittenAtUtc { get; init; }
    public required SetupDraftData Draft { get; init; }
}

public sealed record SetupDraftData
{
    /// <summary>From recovery version 4: the mechanical contract of the draft.</summary>
    public string? Mechanics { get; init; }

    public string? CalculationTitle { get; init; }
    public string? ProjectTitle { get; init; }
    public string? Reference { get; init; }
    public string? Author { get; init; }
    public double? Length { get; init; }
    public MaterialV2? Material { get; init; }
    public SectionV2? Section { get; init; }
    public string? BendingAxis { get; init; }
    public double? InstallationAngleRadians { get; init; }
    public string? SectionDisplayName { get; init; }

    /// <summary>The segments after the first; absent for a beam of one segment.</summary>
    public SetupSegmentData[]? FurtherSegments { get; init; }
}

public sealed record SetupSegmentData
{
    public double? Length { get; init; }
    public MaterialV2? Material { get; init; }
    public SectionV2? Section { get; init; }
    public string? BendingAxis { get; init; }
    public double? InstallationAngleRadians { get; init; }
    public string? SectionDisplayName { get; init; }
}

// The shape of versions 5 and 6. Version 6 can also contain contours.
internal sealed record SetupRecoveryEnvelopeV5
{
    public required int RecoveryVersion { get; init; }
    public required DateTimeOffset WrittenAtUtc { get; init; }
    public required SetupDraftDataV5 Draft { get; init; }
}

internal sealed record SetupDraftDataV5
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }

    public string? CalculationTitle { get; init; }
    public string? ProjectTitle { get; init; }
    public string? Reference { get; init; }
    public string? Author { get; init; }
    public double? Length { get; init; }
    public MaterialV2? Material { get; init; }
    public SectionV2? Section { get; init; }
    public string? BendingAxis { get; init; }
    public InstallationV8? Installation { get; init; }
    public string? SectionDisplayName { get; init; }

    /// <summary>The segments after the first; absent for a beam of one segment.</summary>
    public SetupSegmentDataV5[]? FurtherSegments { get; init; }
}

internal sealed record SetupSegmentDataV5
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }
    public double? Length { get; init; }
    public MaterialV2? Material { get; init; }
    public SectionV2? Section { get; init; }
    public string? BendingAxis { get; init; }
    public InstallationV8? Installation { get; init; }
    public string? SectionDisplayName { get; init; }
}

public sealed record SetupRecoverySnapshot(ProjectSetupDraft Draft, DateTimeOffset WrittenAtUtc);

/// <summary>An independent Create-draft slot, using the same publication ordering as ProjectRecovery.</summary>
public sealed class ProjectSetupRecovery
{
    private const int CurrentVersion = 6;
    private readonly DebouncedSlot<SetupRecoverySnapshot> _slot;
    private readonly IRecoveryStorage _storage;
    private readonly Func<DateTimeOffset> _utcNow;

    public ProjectSetupRecovery(IRecoveryStorage storage, RecoverySlot slot,
        Func<TimeSpan, CancellationToken, Task>? delay = null, Func<DateTimeOffset>? utcNow = null)
        : this(storage, slot, delay, utcNow, published: false) { }

    internal ProjectSetupRecovery(IRecoveryStorage storage, RecoverySlot slot,
        Func<TimeSpan, CancellationToken, Task>? delay, Func<DateTimeOffset>? utcNow, bool published)
    {
        if (slot.Kind != RecoverySlotKind.Setup) throw new ArgumentException("Expected a setup slot.", nameof(slot));
        _storage = storage;
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        _slot = new(storage, slot, Encode, delay, published: published);
        _slot.Failed += e => Failed?.Invoke(e);
    }

    public RecoverySlot Slot => _slot.Slot;
    public event Action<Exception>? Failed;

    public void Schedule(ProjectSetupDraft draft) => _slot.Schedule(new(draft, _utcNow()));

    public Task DeleteAsync() => _slot.DeleteAsync();

    /// <summary>Publishes the draft now (no debounce), e.g. to restore its protection after an aborted discard.</summary>
    internal Task FlushAsync(ProjectSetupDraft draft) => _slot.FlushAsync(new(draft, _utcNow()));

    internal Task CheckpointIfIdleAsync(ProjectSetupDraft draft) => _slot.CheckpointIfIdleAsync(new(draft, _utcNow()));

    /// <inheritdoc cref="DebouncedSlot{TSnapshot}.DiscardAsync"/>
    internal Task<SlotDiscardOutcome> DiscardAsync() => _slot.DiscardAsync();

    /// <inheritdoc cref="DebouncedSlot{TSnapshot}.IsPublished"/>
    internal bool IsPublished => _slot.IsPublished;

    public Task DrainAsync() => _slot.DrainAsync();

    public async Task<SetupRecoverySnapshot?> ReadAsync()
    {
        var bytes = await _storage.ReadAsync(Slot);
        return bytes is null ? null : Decode(bytes);
    }

    /// <summary>Validates and reads one slot's bytes; every defect is a <see cref="ProjectFormatException"/>.</summary>
    public static SetupRecoverySnapshot Decode(byte[] bytes)
    {
        try
        {
            JsonElement root;
            try
            {
                root = JsonElement.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            }
            catch (InvalidOperationException e)
            {
                throw new ProjectFormatException("Invalid setup recovery data: " + e.Message, e);
            }
            if (root.ValueKind != JsonValueKind.Object)
                throw new ProjectFormatException("Setup recovery root must be an object.");
            int number;
            try
            {
                number = root.TryGetProperty("recoveryVersion", out var version) && version.ValueKind == JsonValueKind.Number &&
                    version.TryGetInt32(out int value) ? value : 0;
            }
            catch (InvalidOperationException e)
            {
                throw new ProjectFormatException("Invalid setup recovery data: " + e.Message, e);
            }
            if (number is 5 or CurrentVersion)
                return DecodeCurrent(root.Deserialize<SetupRecoveryEnvelopeV5>(ProjectFileCodec.JsonOptions)!);
            var envelope = root.Deserialize<SetupRecoveryEnvelope>(ProjectFileCodec.JsonOptions)
                ?? throw new ProjectFormatException("Setup recovery root must be an object.");
            if (envelope.RecoveryVersion is not (1 or 2 or 3 or 4) || envelope.WrittenAtUtc == default || envelope.WrittenAtUtc.Offset != TimeSpan.Zero)
                throw new ProjectFormatException("Invalid setup recovery version or UTC timestamp.");
            var d = ProjectFileCodec.Required(envelope.Draft, "draft");
            // Only version 4 states the contract; before it, version 3 is global geometry and 1 and 2 are planar.
            BeamMechanics? stated = envelope.RecoveryVersion == 4 ? ProjectFileCodec.MechanicsFromWire(d.Mechanics) : null;
            var (length, material, section, bending) = ReadSegment(d.Length, d.Material, d.Section, d.BendingAxis, d.InstallationAngleRadians, d.SectionDisplayName, stated);
            var further = (d.FurtherSegments ?? []).Select(entry =>
            {
                var x = ProjectFileCodec.Required(entry, "segment");
                var (segmentLength, segmentMaterial, segmentSection, segmentBending) =
                    ReadSegment(x.Length, x.Material, x.Section, x.BendingAxis, x.InstallationAngleRadians, x.SectionDisplayName, stated);
                return new SetupSegmentDraft(segmentLength, segmentMaterial, segmentSection, segmentBending, x.SectionDisplayName);
            }).ToArray();
            var mechanics = stated ?? (envelope.RecoveryVersion == 3 ? BeamMechanics.GlobalBending : BeamMechanics.LegacyPlanar);
            if (stated is null)
            {
                if (further.Any(segment => segment.Bending.Mode != bending.Mode))
                    throw new ProjectFormatException("Setup segments must share one bending mode.");
                if ((envelope.RecoveryVersion == 3) != (bending is SegmentBending.InstalledGeometry))
                    throw new ProjectFormatException("The bending mode does not match the setup recovery version.");
            }
            var confirmed = further.Select(segment => (segment.Section, segment.Bending)).Prepend((Section: section, Bending: bending))
                .Where(entry => entry.Section is not null)
                .Select(entry => new SectionDescription(entry.Section!, entry.Bending));
            if (!BendingCompatibility.Evaluate(mechanics, confirmed).IsValid)
                throw new ProjectFormatException("The setup sections do not form a compatible beam.");
            (section, bending) = ConvertDraftSection(section, bending);
            for (int i = 0; i < further.Length; i++)
            {
                var old = further[i];
                var (convertedSection, convertedBending) = ConvertDraftSection(old.Section, old.Bending);
                further[i] = old with { Section = convertedSection, Bending = convertedBending };
            }
            ValidateCurrentChain(section, bending, further);
            return new(new(length, material, section, bending, d.SectionDisplayName,
                envelope.RecoveryVersion >= 2 ? ProjectInfo.Optional(d.CalculationTitle) : null,
                envelope.RecoveryVersion >= 2 ? ProjectInfo.Optional(d.ProjectTitle) : null,
                envelope.RecoveryVersion >= 2 ? ProjectInfo.Optional(d.Reference) : null,
                envelope.RecoveryVersion >= 2 ? ProjectInfo.Optional(d.Author) : null, further, BeamMechanics.GlobalBending), envelope.WrittenAtUtc);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid setup recovery data: " + e.Message, e); }
    }

    private static SetupRecoverySnapshot DecodeCurrent(SetupRecoveryEnvelopeV5 envelope)
    {
        if (envelope.WrittenAtUtc == default || envelope.WrittenAtUtc.Offset != TimeSpan.Zero)
            throw new ProjectFormatException("Invalid setup recovery UTC timestamp.");
        var d = ProjectFileCodec.Required(envelope.Draft, "draft");
        bool contours = envelope.RecoveryVersion >= 6;
        var first = ReadCurrentSegment(d.Length, d.Material, d.Section, d.BendingAxis, d.Installation,
            d.SectionDisplayName, d.Extensions, contours);
        var further = (d.FurtherSegments ?? []).Select(entry =>
        {
            var x = ProjectFileCodec.Required(entry, "segment");
            return ReadCurrentSegment(x.Length, x.Material, x.Section, x.BendingAxis, x.Installation,
                x.SectionDisplayName, x.Extensions, contours);
        }).ToArray();
        ValidateCurrentChain(first.Section, first.Bending, further);
        return new(new(first.Length, first.Material, first.Section, first.Bending, first.SectionDisplayName,
            ProjectInfo.Optional(d.CalculationTitle), ProjectInfo.Optional(d.ProjectTitle), ProjectInfo.Optional(d.Reference),
            ProjectInfo.Optional(d.Author), further, BeamMechanics.GlobalBending), envelope.WrittenAtUtc);
    }

    private static SetupSegmentDraft ReadCurrentSegment(double? lengthMeters, MaterialV2? materialDto, SectionV2? sectionDto,
        string? axis, InstallationV8? installation, string? displayName, Dictionary<string, JsonElement>? extensions,
        bool contours)
    {
        if (extensions is not null && (extensions.ContainsKey("installationAngleRadians") || extensions.ContainsKey("mechanics")))
            throw new ProjectFormatException("Historical bending fields are not valid in V5 or later setup recovery.");
        var (length, material, section) = ReadSegmentValues(lengthMeters, materialDto, sectionDto, displayName, contours);
        if (section is null && axis is not null)
            throw new ProjectFormatException("An empty setup segment cannot state a manual axis.");
        var bending = section is null && installation is null
            ? ProjectSetupDraft.EmptyBending(BeamMechanics.GlobalBending)
            : ProjectFileCodec.BendingFromWire(axis, installation);
        return new(length, material, section, bending, displayName);
    }

    private static (ISectionDefinition? Section, SegmentBending Bending) ConvertDraftSection(
        ISectionDefinition? section, SegmentBending bending) => section is not null
        ? ProjectFileCodec.ConvertSegment(section, bending)
        : (null, bending is SegmentBending.InstalledGeometry ? bending : ProjectSetupDraft.EmptyBending(BeamMechanics.GlobalBending));

    private static void ValidateCurrentChain(ISectionDefinition? section, SegmentBending bending,
        IEnumerable<SetupSegmentDraft> further)
    {
        var confirmed = further.Select(segment => (segment.Section, segment.Bending)).Prepend((Section: section, Bending: bending))
            .Where(entry => entry.Section is not null)
            .Select(entry => new SectionDescription(entry.Section!, entry.Bending));
        if (!BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, confirmed).IsValid)
            throw new ProjectFormatException("The setup sections do not form a compatible beam.");
    }

    // The checks every segment of a draft passes, the first one and the further ones alike. Fields may be absent while
    // the user is still typing, but what is present must be valid.
    private static (Length? Length, Material? Material, ISectionDefinition? Section, SegmentBending Bending) ReadSegment(
        double? lengthMeters, MaterialV2? materialDto, SectionV2? sectionDto, string? axisWire, double? installationAngleRadians, string? displayName,
        BeamMechanics? mechanics)
    {
        var (length, material, section) = ReadSegmentValues(lengthMeters, materialDto, sectionDto, displayName);
        // From version 4 a segment without a confirmed section may state no bending at all.
        var bending = mechanics is { } contract && section is null && axisWire is null && installationAngleRadians is null
            ? ProjectSetupDraft.EmptyBending(contract)
            : ProjectFileCodec.BendingFromWire(axisWire, installationAngleRadians);
        // A stated description of an empty segment belongs to the contract as well.
        if (section is null && mechanics is { } stated && (bending is SegmentBending.InstalledGeometry) != (stated == BeamMechanics.GlobalBending))
            throw new ProjectFormatException("The bending description does not match the beam mechanics.");
        if (bending is SegmentBending.PlanarAxis planar && section is not null)
        {
            if (!section.Axes.Any(axis => axis.AxisDesignation == planar.Axis))
                throw new ProjectFormatException("The section does not provide the selected bending axis.");
        }
        if (bending is SegmentBending.InstalledGeometry && section is not null and not IGeometricSectionDefinition)
            throw new ProjectFormatException("Installed geometry requires a geometric section.");
        return (length, material, section, bending);
    }

    private static (Length? Length, Material? Material, ISectionDefinition? Section) ReadSegmentValues(
        double? lengthMeters, MaterialV2? materialDto, SectionV2? sectionDto, string? displayName, bool contours = false)
    {
        var length = lengthMeters is { } meters ? Length.FromMeters(ProjectFileCodec.Number(meters, "length")) : (Length?)null;
        if (length is { Meters: <= 0 }) throw new ProjectFormatException("Setup length must be positive.");
        var material = materialDto is { } m ? ProjectFileCodec.MaterialFromDto(m) : null;
        var section = sectionDto is { } s ? ProjectFileCodec.SectionFromDto(s, contours) : null;
        if (displayName is { } name && (section is null || string.IsNullOrWhiteSpace(name) || name != name.Trim()))
            throw new ProjectFormatException("Invalid setup section display name.");
        return (length, material, section);
    }

    public static byte[] Encode(SetupRecoverySnapshot snapshot)
    {
        var draft = snapshot.Draft;
        var empty = ProjectSetupDraft.EmptyBending(BeamMechanics.GlobalBending);
        // A segment without a section states a bending only when it is more than the placeholder.
        SegmentBending? Stated(ISectionDefinition? section, SegmentBending bending) =>
            section is null && bending == empty ? null : bending;
        var (firstSection, firstBending) = ConvertDraftSection(draft.Section, draft.EffectiveBending);
        var first = Stated(firstSection, firstBending);
        return JsonSerializer.SerializeToUtf8Bytes(new SetupRecoveryEnvelopeV5
        {
            RecoveryVersion = CurrentVersion,
            WrittenAtUtc = snapshot.WrittenAtUtc,
            Draft = new()
            {
                CalculationTitle = draft.CalculationTitle, ProjectTitle = draft.ProjectTitle,
                Reference = draft.Reference, Author = draft.Author,
                Length = draft.Length?.Meters,
                Material = draft.Material is { } m ? ProjectFileCodec.MaterialToDto(m) : null,
                Section = firstSection is { } s ? ProjectFileCodec.SectionToDto(s) : null,
                BendingAxis = first is null ? null : ProjectFileCodec.AxisToWire(first),
                Installation = first is null ? null : ProjectFileCodec.InstallationToWire(first),
                SectionDisplayName = draft.SectionDisplayName,
                FurtherSegments = draft.FurtherSegments is { Count: > 0 } further ? further.Select(g =>
                {
                    var (convertedSection, convertedBending) = ConvertDraftSection(g.Section, g.Bending);
                    var stated = Stated(convertedSection, convertedBending);
                    return new SetupSegmentDataV5
                    {
                        Length = g.Length?.Meters,
                        Material = g.Material is { } material ? ProjectFileCodec.MaterialToDto(material) : null,
                        Section = convertedSection is { } section ? ProjectFileCodec.SectionToDto(section) : null,
                        BendingAxis = stated is null ? null : ProjectFileCodec.AxisToWire(stated),
                        Installation = stated is null ? null : ProjectFileCodec.InstallationToWire(stated),
                        SectionDisplayName = g.SectionDisplayName
                    };
                }).ToArray() : null
            }
        }, ProjectFileCodec.JsonOptions);
    }
}
