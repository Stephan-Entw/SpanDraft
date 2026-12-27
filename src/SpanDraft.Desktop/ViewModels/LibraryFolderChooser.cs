using System.Globalization;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>What the user is told about a folder for the libraries, the same in the settings and on a library page.</summary>
internal static class LibraryFolderTexts
{
    internal static string Noun(bool sections) => sections ? Strings.LibraryNounSections : Strings.LibraryNounMaterials;

    internal static string Problem(LibraryFolderPreview preview) => preview.Problem switch
    {
        LibraryFolderProblem.InUse => Strings.LibraryFolderInUse,
        LibraryFolderProblem.Missing => Strings.LibraryFolderNotFound,
        LibraryFolderProblem.NotWritable => Strings.LibraryFolderNotWritable,
        LibraryFolderProblem.NoSpace => Strings.LibraryFolderNoSpace,
        LibraryFolderProblem.Damaged => Format(Strings.LibraryFolderDamaged, Noun(preview.ProblemIsInSections)),
        LibraryFolderProblem.ForeignFormat => Format(Strings.LibraryFolderForeign, Noun(preview.ProblemIsInSections)),
        LibraryFolderProblem.NewerVersion => Format(Strings.LibraryFolderNewer, Noun(preview.ProblemIsInSections)),
        _ => Strings.LibraryFolderUnsuitable
    };

    /// <summary>What the change does with each library, one line for each.</summary>
    internal static string Lines(LibraryFolderPreview preview)
    {
        static string Line(LibraryFolderStep step, bool sections) => Format(step switch
        {
            LibraryFolderStep.Copy => Strings.LibraryFolderCopy, LibraryFolderStep.Same => Strings.LibraryFolderSame,
            LibraryFolderStep.Update => Strings.LibraryFolderUpdate, LibraryFolderStep.UseTarget => Strings.LibraryFolderUseTarget,
            _ => Strings.LibraryFolderNothing
        }, Noun(sections));
        return Line(preview.Sections, true) + "\n" + Line(preview.Materials, false);
    }

    /// <summary>What a confirmation of the settings will do; one sentence unless the libraries differ in it.</summary>
    internal static string OnConfirmation(LibraryFolderPreview preview)
    {
        var steps = new[] { preview.Sections, preview.Materials }.Where(s => s is not (LibraryFolderStep.Nothing or LibraryFolderStep.Same)).Distinct().ToArray();
        string text = preview.IsEmpty ? Strings.LibraryLocationEmpty : steps switch
        {
            [LibraryFolderStep.Copy] => Strings.LibraryLocationCopy,
            [LibraryFolderStep.Update] => Strings.LibraryLocationUpdate,
            [] or [LibraryFolderStep.UseTarget] => Strings.LibraryLocationUse,
            _ => Strings.LibraryLocationOnOk + "\n" + Lines(preview)
        };
        return Advice(preview) is { } advice ? text + "\n" + advice : text;
    }

    internal static string? Advice(LibraryFolderPreview preview) => preview.Kind switch
    {
        LibraryFolderKind.Network => Strings.LibraryFolderNetwork, LibraryFolderKind.CloudSynced => Strings.LibraryFolderCloud, _ => null
    };

    internal static string Entries(int count, bool sections) => sections
        ? count == 1 ? Strings.LibraryEntriesSectionsOne : Format(Strings.LibraryEntriesSections, count)
        : count == 1 ? Strings.LibraryEntriesMaterialsOne : Format(Strings.LibraryEntriesMaterials, count);

    internal static (string Question, string Detail) Difference(LibraryFolderPreview preview, string current)
    {
        string State(LibraryFolderState state, bool sections) => state.SavedUtc is { } saved
            ? Format(Strings.LibraryFolderSaved, Entries(state.Entries, sections), saved.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)) : Entries(state.Entries, sections);
        var blocks = preview.Differences.Select(d => Format(Strings.LibraryFolderThere, State(d.There, d.IsSections)) + "\n" + Format(Strings.LibraryFolderHere, State(d.Here, d.IsSections)));
        return (preview.Differences.Count == 1 ? Format(Strings.LibraryFolderOther, Noun(preview.Differences[0].IsSections)) : Strings.LibraryFolderOthers,
            string.Join("\n\n", blocks.Append(Format(Strings.LibraryFolderNoMerge, current))));
    }

    private static string Format(string format, params object?[] values) => string.Format(CultureInfo.CurrentCulture, format, values);
}

/// <summary>
/// Lets the user choose a folder for the libraries and examines it at once: a folder that cannot be used is never accepted,
/// and libraries that would take the place of others are agreed to right there. Nothing is changed.
/// </summary>
internal sealed class LibraryFolderChooser(IProjectDialogs dialogs, LibraryFolder folder)
{
    /// <summary>Called before (true) and after (false) every examination, which may take a while on a network drive.</summary>
    public Action<bool>? Examining { get; init; }
    /// <summary>The place that asks is gone; nothing is shown any more.</summary>
    public Func<bool>? IsAbandoned { get; init; }

    /// <returns>Whether a usable folder was chosen, and what a change to it does; null for the folder in use.</returns>
    public async Task<(bool IsChosen, LibraryFolderPreview? Preview)> ChooseAsync(string start)
    {
        while (true)
        {
            string? target;
            try { target = await dialogs.PickLibraryFolderAsync(Strings.LibraryFolderTitle, start); }
            catch (IOException e) { await dialogs.ShowErrorAsync(e.Message); return default; }
            if (target is null || IsAbandoned?.Invoke() == true) return default;
            LibraryFolderPreview preview;
            Examining?.Invoke(true);
            try { preview = await Task.Run(() => folder.InspectAsync(target)); }
            finally { Examining?.Invoke(false); }
            if (IsAbandoned?.Invoke() == true) return default;
            if (preview.Problem == LibraryFolderProblem.InUse && folder.IsCurrent(preview.Folder)) return (true, null);
            if (preview.Problem == LibraryFolderProblem.None)
            {
                if (preview.Differences.Count == 0) return (true, preview);
                var (question, comparison) = LibraryFolderTexts.Difference(preview, folder.Current);
                return await dialogs.ConfirmLibraryFileActionAsync(question, comparison, Strings.LibraryFolderUseThere) ? (true, preview) : default;
            }
            if (!await dialogs.ConfirmLibraryFileActionAsync(LibraryFolderTexts.Problem(preview), preview.Folder + "\n\n" + Strings.LibraryFolderKept,
                    Strings.LibraryFolderChooseOther)) return default;
        }
    }
}
