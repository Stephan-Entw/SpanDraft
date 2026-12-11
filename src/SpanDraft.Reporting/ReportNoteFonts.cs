using System.Globalization;
using System.Text;
using SkiaSharp;

namespace SpanDraft.Reporting;

// A report owns its fallback faces; preparation and drawing use the same resolved fonts.
internal sealed class ReportNoteFonts : IDisposable
{
    private readonly Dictionary<int, SKTypeface?> faces = [];
    private readonly Dictionary<int, bool> bundled = [];
    private readonly Func<int, SKTypeface?> resolve;
    private readonly SKFont regular = new(ReportFonts.Face(false, false), 7.5f);

    internal ReportNoteFonts(Func<int, SKTypeface?>? resolve = null) =>
        this.resolve = resolve ?? (scalar => SKFontManager.Default.MatchCharacter(scalar));

    internal static bool IsInvisibleFormat(Rune rune) => Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format
        || rune.Value is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF;

    internal bool IsBundled(Rune rune)
    {
        if (!bundled.TryGetValue(rune.Value, out bool supported))
            bundled[rune.Value] = supported = regular.ContainsGlyphs(rune.ToString());
        return supported;
    }

    internal SKTypeface? Fallback(Rune rune)
    {
        if (faces.TryGetValue(rune.Value, out var face)) return face;
        face = resolve(rune.Value);
        if (face is not null)
        {
            try
            {
                using var font = new SKFont(face, 7.5f);
                if (!font.ContainsGlyphs(rune.ToString())) { face.Dispose(); face = null; }
            }
            catch { face?.Dispose(); throw; }
        }
        faces.Add(rune.Value, face);
        return face;
    }

    internal string Prepare(string note, out bool substituted)
    {
        var result = new StringBuilder(note.Length);
        substituted = false;
        foreach (var rune in note.EnumerateRunes())
        {
            if (rune.Value == '\n') { result.Append('\n'); continue; }
            if (rune.Value == '\t') { result.Append("    "); continue; }
            if (IsInvisibleFormat(rune)) { result.Append(rune.ToString()); continue; }
            bool noncharacter = (rune.Value & 0xFFFE) == 0xFFFE || rune.Value is >= 0xFDD0 and <= 0xFDEF;
            if (!noncharacter && Rune.GetUnicodeCategory(rune) != UnicodeCategory.Control && (IsBundled(rune) || Fallback(rune) is not null))
                result.Append(rune.ToString());
            else { result.Append(Marker(rune)); substituted = true; }
        }
        return result.ToString();
    }

    internal static string Marker(Rune rune) => $"[U+{rune.Value:X4}]";

    public void Dispose()
    {
        regular.Dispose();
        foreach (var face in faces.Values) face?.Dispose();
        faces.Clear();
    }
}
