using SpanDraft.Desktop.Libraries;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// What an editing session of the section library remembers besides the draft itself (which lives in the editor): the entry it
/// was started from and the group instance it expects, so that an external change never replaces the draft and a conflict is
/// reported at save time.
/// </summary>
internal sealed record SectionEditSession(SectionLibraryEntry? Original, bool IsDuplicate, SectionLibraryGroup? DuplicateGroup,
    SectionLibraryEntry? OriginSelection);
