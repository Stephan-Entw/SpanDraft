using System.Globalization;
using System.Text;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Reporting;

internal sealed partial class ReportDocument
{
    private string[] PrepareAndWrapNote(string note, float width)
    {
        string prepared = noteFonts.Prepare(note, out bool substituted);
        HasNoteCharacterSubstitutions |= substituted;
        return WrapObjectNote(prepared, width);
    }

    // Count measured characters in tests, independently of machine speed.
    internal string[] WrapObjectNote(string prepared, float width, Action<int>? measured = null)
    {
        var lines = new List<string>();
        foreach (string paragraph in prepared.Split('\n'))
        {
            if (paragraph.Length == 0) { lines.Add(""); continue; }
            int[] elements = StringInfo.ParseCombiningCharacters(paragraph);
            int start = 0;
            while (start < elements.Length)
            {
                int remaining = elements.Length - start;
                int low = 0, high = Math.Min(4, remaining);
                while (Measure(high) <= width)
                {
                    low = high;
                    if (high == remaining) break;
                    high = Math.Min(remaining, high * 2);
                }
                if (low < high)
                {
                    while (low + 1 < high)
                    {
                        int middle = (low + high) / 2;
                        if (Measure(middle) <= width) low = middle; else high = middle;
                    }
                }
                if (low == 0)
                {
                    // An indivisible grapheme wider than the table is represented by its scalars.
                    // This retains all information and allows the markers to wrap independently.
                    int begin = elements[start];
                    int end = start + 1 == elements.Length ? paragraph.Length : elements[start + 1];
                    string markers = string.Join(" ", paragraph[begin..end].EnumerateRunes().Select(ReportNoteFonts.Marker));
                    HasNoteCharacterSubstitutions = true;
                    lines.AddRange(WrapObjectNote(markers, width, measured));
                    start++;
                    continue;
                }
                int lineStart = elements[start];
                int lineEnd = start + low == elements.Length ? paragraph.Length : elements[start + low];
                int space = lineEnd == paragraph.Length ? -1 : paragraph.LastIndexOf(' ', lineEnd - 1, lineEnd - lineStart);
                if (space > lineStart)
                {
                    lineEnd = space;
                    while (start < elements.Length && elements[start] < lineEnd) start++;
                }
                else start += low;
                lines.Add(paragraph[lineStart..lineEnd]);
                while (start < elements.Length && paragraph[elements[start]] == ' ') start++;

                float Measure(int count)
                {
                    int begin = elements[start];
                    int end = start + count == elements.Length ? paragraph.Length : elements[start + count];
                    measured?.Invoke(end - begin);
                    using var layout = new ReportTextLayout((TechnicalText)paragraph[begin..end], 7.5f,
                        allowFallback: true, noteFonts: noteFonts);
                    return layout.Width;
                }
            }
        }
        return lines.ToArray();
    }
}
