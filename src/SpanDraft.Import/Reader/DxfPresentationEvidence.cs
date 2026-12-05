namespace SpanDraft.Import.Reader;

internal sealed partial class DxfSource
{
    private readonly List<DxfRecord> presentationSubjects = [];
    private readonly List<DxfRecord> referenceSources = [];
    private readonly Dictionary<ulong, DxfRecord> tables = [];
    private readonly HashSet<ulong> headerReferences = [];

    private static bool IsReferenceGroup(int code) =>
        code is >= 320 and <= 369 or >= 390 and <= 399 or 480 or 481 or 1005;

    private void AddEvidence(DxfRecord record)
    {
        if (record.References.Count != 0)
            referenceSources.Add(record);
        if (record.Type is "ACDBDETAILVIEWSTYLE" or "ACDBSECTIONVIEWSTYLE" or "CELLSTYLEMAP" ||
            record.Type == "STYLE" && string.IsNullOrEmpty(record.Name))
            presentationSubjects.Add(record);
        if (record.Section == "TABLES" && record.Handle is > 0)
            tables.TryAdd(record.Handle.Value, record);
    }

    internal HashSet<string> ProvePresentationLoss(CancellationToken token)
    {
        var candidates = new HashSet<string>(StringComparer.Ordinal);
        var unresolved = new HashSet<string>(StringComparer.Ordinal);
        if (presentationSubjects.Count == 0)
            return candidates;
        var byHandle = new Dictionary<ulong, DxfRecord>();
        foreach (var record in presentationSubjects)
        {
            token.ThrowIfCancellationRequested();
            if (record.Handle is not { } handle || headerReferences.Contains(handle) || HandleCounts.GetValueOrDefault(handle) != 1 ||
                !HasPresentationOwner(record) || !HasPresentationTargets(record, token))
            {
                unresolved.Add(record.Type);
                continue;
            }
            byHandle.Add(handle, record);
            candidates.Add(record.Type);
        }

        var owned = new HashSet<ulong>();
        foreach (var source in referenceSources)
        {
            token.ThrowIfCancellationRequested();
            foreach (var (code, target, inControl) in source.References)
            {
                token.ThrowIfCancellationRequested();
                if (!byHandle.TryGetValue(target, out var subject))
                    continue;
                bool presentation = subject.Type == "STYLE"
                    ? !inControl && source is { Section: "TABLES", Type: "LTYPE" } && code == 340
                    : !inControl && source.Section == "OBJECTS" && source.Handle == subject.Owner &&
                        code == (subject.Type == "CELLSTYLEMAP" ? 360 : 350);
                if (!presentation)
                    unresolved.Add(subject.Type);
                else if (subject.Type != "STYLE")
                    owned.Add(target);
            }
        }
        foreach (var (handle, subject) in byHandle)
        {
            token.ThrowIfCancellationRequested();
            if (subject.Type != "STYLE" && !owned.Contains(handle))
                unresolved.Add(subject.Type);
        }
        candidates.ExceptWith(unresolved);
        return candidates;
    }

    private bool HasPresentationOwner(DxfRecord subject)
    {
        if (subject.Owner is not { } owner || HandleCounts.GetValueOrDefault(owner) != 1)
            return false;
        if (subject.Type == "STYLE")
            return subject.Section == "TABLES" &&
                tables.GetValueOrDefault(owner) is { Type: "TABLE", Name: "STYLE" };

        if (subject.Section != "OBJECTS" || Objects.GetValueOrDefault(owner) is not
            { Type: "DICTIONARY", InvalidDictionary: false, Owner: { } parent, DictionaryEntries: { } entries } ||
            HandleCounts.GetValueOrDefault(parent) != 1)
            return false;

        if (subject.Type == "CELLSTYLEMAP")
            return entries.TryGetValue("ACAD_ROUNDTRIP_2008_TABLESTYLE_CELLSTYLEMAP", out ulong cellMap) &&
                cellMap == subject.Handle &&
                Objects.GetValueOrDefault(parent) is { Type: "TABLESTYLE", ExtensionDictionary: { HasValue: true } extension } &&
                extension.Value == owner;

        string key = subject.Type == "ACDBDETAILVIEWSTYLE" ? "ACAD_DETAILVIEWSTYLE" : "ACAD_SECTIONVIEWSTYLE";
        return Objects.GetValueOrDefault(parent) is
            { Type: "DICTIONARY", Owner: 0, InvalidDictionary: false, DictionaryEntries: { } root } &&
            root.TryGetValue(key, out ulong dictionary) && dictionary == owner;
    }

    private bool HasPresentationTargets(DxfRecord subject, CancellationToken token)
    {
        if (subject.InvalidGroup is not null || subject.ExtensionDictionary.Presence != RawPresence.Missing)
            return false;
        foreach (var (code, target, _) in subject.References)
        {
            token.ThrowIfCancellationRequested();
            if (code == 330 && target == subject.Owner)
                continue;
            if (subject.Type == "STYLE" || code != 340 || HandleCounts.GetValueOrDefault(target) != 1 ||
                tables.GetValueOrDefault(target) is not { Type: "STYLE" or "LTYPE" })
                return false;
        }
        return true;
    }
}
