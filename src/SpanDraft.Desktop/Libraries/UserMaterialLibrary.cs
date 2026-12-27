using SpanDraft.Core.Materials;

namespace SpanDraft.Desktop.Libraries;

/// <summary>
/// The user's materials in order, with unique names. A library published by the service is frozen; changes are made on a new
/// one that shares the immutable entries.
/// </summary>
public sealed class UserMaterialLibrary
{
    private readonly NamedLibraryEntries<Material> entries;
    private bool frozen;

    public UserMaterialLibrary(IEnumerable<Material>? entries = null) =>
        this.entries = new(entries ?? [], entry => entry.Name);

    public IReadOnlyList<Material> All => entries.All;
    public Material? Find(string name) => entries.Find(name);
    public bool IsFrozen => frozen;
    public void Add(Material entry) { EnsureMutable(); RequireStrengthType(entry); entries.Add(entry); }
    public void Replace(string oldName, Material entry) { EnsureMutable(); RequireStrengthType(entry); entries.Replace(oldName, entry); }

    internal void Freeze() => frozen = true;

    private void EnsureMutable()
    {
        if (frozen) throw new InvalidOperationException("A published library is read-only.");
    }

    private static void RequireStrengthType(Material entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.StrengthType is null)
            throw new ArgumentException("A new or replaced material requires a strength type.", nameof(entry));
    }
    public bool Remove(string name) { EnsureMutable(); return entries.Remove(name); }
}
