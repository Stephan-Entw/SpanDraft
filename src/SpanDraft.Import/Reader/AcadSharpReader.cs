using System.Diagnostics;
using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using ACadSharp;
using ACadSharp.Exceptions;
using ACadSharp.IO;

namespace SpanDraft.Import.Reader;

internal sealed class AcadSharpReader : ICadReader
{
    internal const int MaximumSourceBytes = 64 * 1024 * 1024;
    private static readonly SemaphoreSlim ReaderSlot = new(1, 1);

    public CadReadResult Read(Stream source, CadFormat expectedFormat, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var diagnostics = new CadReadLog();
        var step = CadReadStep.Source;
        bool entered = false;

        try
        {
            byte[] snapshot;
            using (source)
            {
                if (expectedFormat is not (CadFormat.Dxf or CadFormat.Dwg) ||
                    !source.CanRead || !source.CanSeek || source.Position != 0)
                    return Failure(diagnostics, CadDiagnosticCode.InvalidSource, step,
                        "Expected DXF or DWG and a readable, seekable stream at position zero.");

                ReaderSlot.Wait(cancellationToken);
                entered = true;
                snapshot = Snapshot(source, cancellationToken);
            }

            step = CadReadStep.Format;
            bool binaryDxf = snapshot.AsSpan().StartsWith(DxfSource.BinarySignature);
            string? dwgVersion = DwgVersion(snapshot);
            if ((expectedFormat == CadFormat.Dxf && dwgVersion is not null) ||
                (expectedFormat == CadFormat.Dwg && (dwgVersion is null || binaryDxf)))
                return Failure(diagnostics, CadDiagnosticCode.FormatMismatch, step, "The source does not match the expected CAD format.");

            var budget = new CadReadBudget();
            var dxf = expectedFormat == CadFormat.Dxf
                ? DxfSource.Inspect(snapshot, binaryDxf, budget, cancellationToken) : null;
            var dwg = expectedFormat == CadFormat.Dwg ? new DwgSource(budget, cancellationToken) : null;

            step = CadReadStep.Reader;
            cancellationToken.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(snapshot, writable: false);
            CadDocument document;
            if (expectedFormat == CadFormat.Dxf)
            {
                diagnostics.HasOrphanSplineComponent = dxf?.HasOrphanSplineComponent == true;
                diagnostics.ProvedPresentationTypes = dxf!.ProvePresentationLoss(cancellationToken);
                using var reader = new DxfReader(stream, diagnostics.ReaderNotice);
                reader.Configuration = new() { KeepUnknownEntities = true, KeepUnknownNonGraphicalObjects = true };
                document = reader.Read();
            }
            else
            {
                using var reader = new DwgReader(stream, diagnostics.ReaderNotice);
                reader.Configuration = new() { KeepUnknownEntities = true, KeepUnknownNonGraphicalObjects = true, ReadSummaryInfo = false };
                reader.OnProgress += dwg!.Observe;
                document = reader.Read();
            }

            diagnostics.ThrowUnexpected();
            cancellationToken.ThrowIfCancellationRequested();
            step = CadReadStep.Extraction;
            var encoding = expectedFormat == CadFormat.Dwg ? CadEncoding.Dwg : binaryDxf ? CadEncoding.DxfBinary : CadEncoding.DxfAscii;
            var raw = new CadExtraction(document, encoding, dwgVersion, dxf, dwg, budget, diagnostics, cancellationToken).Extract();
            cancellationToken.ThrowIfCancellationRequested();
            return new(raw is null ? CadReadStatus.Failed : diagnostics.Incomplete ? CadReadStatus.Partial : CadReadStatus.Complete,
                raw, diagnostics.Snapshot());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            diagnostics.Add(new(CadDiagnosticCode.Cancelled, CadDiagnosticSeverity.Information, step, CadImpact.None, default,
                "The CAD read was cancelled."));
            return new(CadReadStatus.Cancelled, null, diagnostics.Snapshot());
        }
        catch (CadLimitException ex)
        {
            return Failure(diagnostics, CadDiagnosticCode.ResourceLimit, step, ex.Message);
        }
        catch (CadNotSupportedException ex) when (step is CadReadStep.Format or CadReadStep.Reader)
        {
            return Failure(diagnostics, CadDiagnosticCode.UnsupportedVersion, step, ex.Message);
        }
        catch (Exception ex) when (step != CadReadStep.Extraction && IsInputFailure(ex))
        {
            diagnostics.ThrowUnexpected();
            var code = step switch
            {
                CadReadStep.Source => CadDiagnosticCode.SourceReadFailed,
                CadReadStep.Format => CadDiagnosticCode.InvalidSource,
                _ => CadDiagnosticCode.ReaderFailed,
            };
            return Failure(diagnostics, code, step, ex.Message);
        }
        finally
        {
            if (entered)
                ReaderSlot.Release();
        }
    }

    private static byte[] Snapshot(Stream stream, CancellationToken token)
    {
        long length = stream.Length;
        if (length <= 0)
            throw new InvalidDataException("The CAD source is empty.");
        if (length > MaximumSourceBytes)
            throw new CadLimitException("CAD source exceeds the 64 MiB staging limit.");

        var snapshot = new byte[(int)length];
        for (int offset = 0; offset < snapshot.Length;)
        {
            token.ThrowIfCancellationRequested();
            int read = stream.Read(snapshot.AsSpan(offset, Math.Min(64 * 1024, snapshot.Length - offset)));
            if (read == 0)
                throw new EndOfStreamException("The CAD source ended before its declared length.");
            offset += read;
        }
        token.ThrowIfCancellationRequested();
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("The CAD source grew while it was being read.");
        return snapshot;
    }

    private static string? DwgVersion(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 6 || !bytes.StartsWith("AC"u8))
            return null;
        foreach (byte value in bytes[2..6])
            if (value is < (byte)'0' or > (byte)'9')
                return null;
        return Encoding.ASCII.GetString(bytes[..6]);
    }

    private static CadReadResult Failure(CadReadLog diagnostics, CadDiagnosticCode code, CadReadStep step, string message)
    {
        diagnostics.Add(new(code, CadDiagnosticSeverity.Error, step, CadImpact.ContourCompletenessUncertain, default, message));
        return new(CadReadStatus.Failed, null, diagnostics.Snapshot());
    }

    internal static bool IsInputFailure(Exception ex) =>
        ex is IOException or InvalidDataException or FormatException or DxfException or DwgException or CadNotSupportedException;
}

internal sealed class CadReadBudget
{
    private const int MaximumItems = 1_000_000;
    private const long MaximumVariableBytes = 128L * 1024 * 1024;
    private int items;
    private long bytes;

    public void Charge(int count, long variableBytes = 0)
    {
        if (count > MaximumItems - items || variableBytes > MaximumVariableBytes - bytes)
            throw new CadLimitException("CAD data exceeds the staging limit for materialized items or variable data.");
        items += count;
        bytes += variableBytes;
    }

    public string? Text(string? text)
    {
        Charge(0, (long)(text?.Length ?? 0) * sizeof(char));
        return text;
    }
}

internal sealed class CadLimitException(string message) : Exception(message);

internal sealed class CadReadLog
{
    private const int MaximumDiagnostics = 1024;
    private const long MaximumTextCharacters = 4 * 1024 * 1024;
    private readonly List<CadDiagnostic> items = [];
    private long characterCount;
    private int omitted;
    private ExceptionDispatchInfo? unexpected;

    public bool Incomplete { get; private set; }

    public void Add(CadDiagnostic item, bool loss = true)
    {
        Incomplete |= loss;
        long cost = (long)item.Description.Length + (item.ReaderMessage?.Length ?? 0) + (item.ReaderException?.Length ?? 0);
        if (items.Count >= MaximumDiagnostics - 1 || cost > MaximumTextCharacters - characterCount)
        {
            omitted++;
            Incomplete = true;
            return;
        }
        characterCount += cost;
        items.Add(item);
    }

    public void ReaderNotice(object sender, NotificationEventArgs notice)
    {
        if (notice.Exception is { } exception && !IsReaderDataFailure(exception))
            unexpected ??= ExceptionDispatchInfo.Capture(exception);

        bool loss = notice.NotificationType is NotificationType.Error or NotificationType.Warning
            or NotificationType.NotSupported or NotificationType.NotImplemented;
        bool presentation = loss && notice.Exception is null && IsProvedPresentationNotice(notice);
        Add(new(CadDiagnosticCode.ReaderNotice,
            notice.NotificationType == NotificationType.Error ? CadDiagnosticSeverity.Error
                : loss ? CadDiagnosticSeverity.Warning : CadDiagnosticSeverity.Information,
            CadReadStep.Reader, presentation ? CadImpact.OptionalInformation :
                loss ? CadImpact.ContourCompletenessUncertain : CadImpact.None, default,
            $"CAD reader notification ({notice.NotificationType}).", ReaderMessage: notice.Message,
            ReaderException: notice.Exception?.Message), loss && !presentation);
    }

    public void ThrowUnexpected() => unexpected?.Throw();

    public bool HasOrphanSplineComponent { get; set; }
    internal HashSet<string>? ProvedPresentationTypes { get; set; }

    private bool IsProvedPresentationNotice(NotificationEventArgs notice)
    {
        // The text chooses a pinned reader event family. Every possible source subject of that
        // family must independently pass the source dependency proof before changing its impact.
        if (ProvedPresentationTypes is not { Count: > 0 } proved)
            return false;
        string? type = notice.NotificationType switch
        {
            NotificationType.NotImplemented => notice.Message switch
            {
                "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: ACDBDETAILVIEWSTYLE" => "ACDBDETAILVIEWSTYLE",
                "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: ACDBSECTIONVIEWSTYLE" => "ACDBSECTIONVIEWSTYLE",
                "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: CELLSTYLEMAP" => "CELLSTYLEMAP",
                _ => null,
            },
            NotificationType.Warning => notice.Message switch
            {
                "[ACDBDETAILVIEWSTYLE] Unidentified subclass AcDbModelDocViewStyle" or
                "[ACDBDETAILVIEWSTYLE] Unidentified subclass AcDbDetailViewStyle" => "ACDBDETAILVIEWSTYLE",
                "[ACDBSECTIONVIEWSTYLE] Unidentified subclass AcDbModelDocViewStyle" or
                "[ACDBSECTIONVIEWSTYLE] Unidentified subclass AcDbSectionViewStyle" => "ACDBSECTIONVIEWSTYLE",
                "[CELLSTYLEMAP] Unidentified subclass AcDbCellStyleMap" => "CELLSTYLEMAP",
                _ when notice.Message.StartsWith("Entry without a name found in STYLE at line ", StringComparison.Ordinal) &&
                    int.TryParse(notice.Message.AsSpan("Entry without a name found in STYLE at line ".Length),
                        System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _) => "STYLE",
                _ => null,
            },
            _ => null,
        };
        return type is not null && proved.Contains(type);
    }

    private bool IsReaderDataFailure(Exception exception)
    {
        if (exception is TargetInvocationException { InnerException: { } inner })
            exception = inner;

        // The pinned DXF reader indexes the last spline point even when no X group preceded Y or Z.
        if (HasOrphanSplineComponent && exception is ArgumentOutOfRangeException { ParamName: "index" } &&
            new StackTrace(exception).GetFrames().Any(frame => frame.GetMethod() is { Name: "readSpline",
                DeclaringType.FullName: "ACadSharp.IO.DXF.DxfStreamReader.DxfSectionReaderBase" }))
            return true;

        return AcadSharpReader.IsInputFailure(exception) ||
            exception is ArgumentOutOfRangeException { TargetSite.DeclaringType.FullName:
                "ACadSharp.Entities.Circle" or "ACadSharp.Entities.Ellipse" or "ACadSharp.Entities.Insert" };
    }

    public ImmutableArray<CadDiagnostic> Snapshot()
    {
        if (omitted == 0)
            return [.. items];
        return [.. items, new(CadDiagnosticCode.DiagnosticsOmitted, CadDiagnosticSeverity.Warning,
            CadReadStep.Extraction, CadImpact.ContourCompletenessUncertain, default,
            $"{omitted} CAD diagnostic(s) exceeded the staging limit.")];
    }
}
