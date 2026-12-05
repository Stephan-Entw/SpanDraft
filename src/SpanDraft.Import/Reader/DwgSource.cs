using ACadSharp.IO;

namespace SpanDraft.Import.Reader;

// Read-stage progress exposes the declaration before the builder discards an unresolved XDictionary.
internal sealed class DwgSource(CadReadBudget budget, CancellationToken token)
{
    private readonly Dictionary<ulong, RawField<ulong>> inserts = [];

    internal void Observe(object sender, ProgressEventArgs progress)
    {
        token.ThrowIfCancellationRequested();
        if (progress.Stage != ReadStage.Read ||
            progress.Current is not { Handle: > 0, ObjectName: "INSERT" or "MINSERT" } item)
            return;

        budget.Charge(1, 40);
        var extension = item.XDictHandle is > 0 ? RawField<ulong>.Stored(item.XDictHandle.Value) : default;
        if (!inserts.TryAdd(item.Handle, extension))
            inserts[item.Handle] = RawField<ulong>.Unavailable;
    }

    internal RawField<ulong> InsertExtension(ulong handle) =>
        inserts.GetValueOrDefault(handle, RawField<ulong>.Unavailable);
}
