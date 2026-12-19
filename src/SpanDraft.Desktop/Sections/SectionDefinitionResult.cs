using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Sections;

/// <param name="DisplayName">The name the user chose; null for an automatic name.</param>
/// <param name="StoredAutomaticName">
/// The generated name an automatically named library entry was stored with. It stays the name while the definition is
/// unchanged, so that a different language or unit setting does not rename the entry; exclusive with <paramref name="DisplayName"/>.
/// </param>
public sealed record SectionDefinitionInitialState(ISectionDefinition Section, SegmentBending Bending,
    string? DisplayName = null, string? StoredAutomaticName = null);

public sealed record SectionDefinitionResult(ISectionDefinition Section, SegmentBending Bending, string DisplayName,
    bool IsAutomaticName = false);

/// <summary>Library access only; the definition editor does not own a project or persistence.</summary>
public interface ISectionDefinitionLibrary
{
    IReadOnlyList<SectionLibraryEntry> Entries { get; }
    bool CanSave { get; }
    string? Error { get; }
    bool ContainsName(string name);
    Task<string?> SaveAsync(SectionLibraryEntry entry);
    Task<string?> DeleteAsync(SectionLibraryEntry entry);
}

internal sealed class SectionDefinitionLibrary(MainWindowViewModel main) : ISectionDefinitionLibrary
{
    public IReadOnlyList<SectionLibraryEntry> Entries => main.UserSections.All;
    public bool CanSave => main.CanSaveSections && !main.IsBusy;
    /// <summary>Why the library cannot take changes now: a failure, an open review or a file changed elsewhere.</summary>
    public string? Error => main.SectionLibraryBlocked;
    public bool ContainsName(string name) => main.UserSections.Find(name) is not null;
    public Task<string?> SaveAsync(SectionLibraryEntry entry) => main.SaveSectionAsync(entry);
    public Task<string?> DeleteAsync(SectionLibraryEntry entry) => main.DeleteSectionAsync(entry);
}
