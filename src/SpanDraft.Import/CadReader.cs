using System.Collections.Immutable;

namespace SpanDraft.Import;

public enum CadFormat { Dxf, Dwg }
public enum CadEncoding { DxfAscii, DxfBinary, Dwg }
public enum CadReadStatus { Complete, Partial, Failed, Cancelled }

public interface ICadReader
{
    /// <summary>Reads one drawing and disposes the source. The stream must be readable, seekable and at position zero.</summary>
    CadReadResult Read(Stream source, CadFormat expectedFormat, CancellationToken cancellationToken = default);
}

public static class CadReaders
{
    public static ICadReader CreateDefault() => new Reader.AcadSharpReader();
}

public sealed class CadReadResult
{
    internal CadReadResult(CadReadStatus status, RawCadDocument? document, ImmutableArray<CadDiagnostic> diagnostics)
    {
        Status = status;
        Document = document;
        Diagnostics = diagnostics;
    }

    public CadReadStatus Status { get; }
    public RawCadDocument? Document { get; }
    public ImmutableArray<CadDiagnostic> Diagnostics { get; }
}

public enum CadDiagnosticCode
{
    InvalidSource, FormatMismatch, UnsupportedVersion, SourceReadFailed, ReaderFailed, ReaderNotice,
    MissingDocumentStructure, SourceInventoryMismatch, InvalidField, FieldUnavailable, UnsupportedEntity,
    UnsupportedBlock, MissingReference, AmbiguousReference, ExternalReference, CyclicReference, UnresolvedClip,
    ResourceLimit, DiagnosticsOmitted, Cancelled, UnverifiedObjectDependency,
}

public enum CadDiagnosticSeverity { Information, Warning, Error }
public enum CadReadStep { Source, Format, Reader, Extraction, References }
public enum CadImpact { None, OptionalInformation, GeometryUnavailable, ContourCompletenessUncertain, ReferenceUnresolved }

public readonly record struct CadDiagnosticScope(RawBlockId? Block = null, RawEntityId? Entity = null, string? Field = null);

public sealed record CadDiagnostic(
    CadDiagnosticCode Code, CadDiagnosticSeverity Severity, CadReadStep Step, CadImpact Impact,
    CadDiagnosticScope Scope, string Description, RawOrigin? Origin = null, RawLocation? Location = null,
    string? ReaderMessage = null, string? ReaderException = null);
