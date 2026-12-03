using System.Text;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

// Tiny hand-authored ASCII DXF drawings whose expected content is visible in the source text.
internal static class CadImportTestDrawing
{
    internal static string Legacy(string entities, string blocks = "") => Drawing("AC1009", entities, blocks);

    internal static string Modern(string entities) => Drawing("AC1015", entities, "");

    internal static CadReadResult Read(string text) => CadReaders.CreateDefault().Read(
        new MemoryStream(Encoding.ASCII.GetBytes(text)), CadFormat.Dxf, TestContext.Current.CancellationToken);

    internal static string Line(double x1, double y1, double x2, double y2) =>
        FormattableString.Invariant($"0\nLINE\n8\n0\n10\n{x1}\n20\n{y1}\n30\n0\n11\n{x2}\n21\n{y2}\n31\n0\n");

    // A conforming R13+ record; the pre-R13 form above is not usable there.
    internal static string ModernLine(double x1, double y1, double x2, double y2, string? handle = null) =>
        "0\nLINE\n" + (handle is null ? "" : $"5\n{handle}\n") + "100\nAcDbEntity\n8\n0\n100\nAcDbLine\n" +
        FormattableString.Invariant($"10\n{x1}\n20\n{y1}\n30\n0\n11\n{x2}\n21\n{y2}\n31\n0\n");

    private static string Drawing(string version, string entities, string blocks) =>
        $"999\nFixture\n0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\n{version}\n0\nENDSEC\n" +
        $"0\nSECTION\n2\nBLOCKS\n{blocks}0\nENDSEC\n0\nSECTION\n2\nENTITIES\n{entities}0\nENDSEC\n0\nEOF\n";
}
