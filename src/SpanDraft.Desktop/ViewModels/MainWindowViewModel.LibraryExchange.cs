using System.Globalization;
using Avalonia.Platform.Storage;
using SpanDraft.Core.Materials;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.Services;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Passing library entries on and taking them over: export of everything, groups or single entries, import of another library
/// file and of several drawings at once. An import adds to the library after a preview; restoring a version is another action.
/// </summary>
public sealed partial class MainWindowViewModel
{
    internal bool CanImportLibrary(bool sections) => (sections ? CanSaveSections : CanSaveMaterials) && !IsBusy && LibraryEditor is null
        && _libraryPage is not MaterialSelectionViewModel { IsEditing: true };

    internal bool CanExportLibrary(bool sections)
    {
        var view = FileState(sections);
        return view.File is not null && view.Failure is null && !IsBusy && (sections ? UserSections.All.Count : UserMaterials.All.Count) > 0;
    }

    /// <summary>
    /// Lets the user choose entries and writes them to a library file of their own. An entry the user chose on the page is
    /// selected at first, otherwise everything.
    /// </summary>
    internal Task ExportLibraryAsync(bool sections) => LibraryFileActionAsync(async () =>
    {
        if (_dialogs is null) return null;
        var model = new LibraryExportModel(Format(Strings.LibraryExportTitle, Noun(sections)), sections ? SectionGroups() : MaterialGroups(),
            sections ? (_libraryPage as SectionLibraryViewModel)?.ChosenName : (_libraryPage as MaterialSelectionViewModel)?.ChosenName,
            (selected, all) => Format(sections ? Strings.SectionLibraryFilteredCount : Strings.LibraryExportMaterialsCount, selected, all));
        if (!await _dialogs.ChooseLibraryExportAsync(model) || !model.CanExport) return null;
        string? path = await _dialogs.PickLibraryExportPathAsync(Format(Strings.LibraryExportTitle, Noun(sections)), Noun(sections));
        if (path is null) return null;
        var selected = model.Selected;
        var failure = sections ? await _services.Sections.ExportAsync(selected, path) : await _services.Materials.ExportAsync(selected, path);
        return failure switch
        {
            null => Done(Format(Strings.LibraryExportDone, Entries(selected.Count, sections), Path.GetFileName(path))),
            ArgumentException => Failed(Strings.LibraryExportItself),
            _ when IsDiskFull(failure) => Failed(Strings.LibraryExportDiskFull),
            _ => Failed(Strings.LibraryExportFailed)
        };
    });

    private IEnumerable<(string, IReadOnlyList<LibraryExportEntry>)> SectionGroups()
    {
        var library = UserSections;
        // The same texts as on the page, so the search finds the same.
        var entries = SectionLibraryListBuilder.Entries(library, ResultPresentation).OrderBy(e => e.Choice.Entry.Name, NaturalComparer.Instance)
            .ToLookup(e => library.GroupOf(e.Choice.Entry) is { } group ? (group.Name, (SectionEditorType?)null) : (null, e.Choice.Type),
                e => new LibraryExportEntry(e.Choice.Entry.Name, e.SearchText, Form: e.Choice.Type));
        return library.Groups.Select(g => (SectionGroupLabels.Own(g), (IReadOnlyList<LibraryExportEntry>)entries[(g.Name, null)].ToArray()))
            .Concat(SectionForms.All.Select(form => (SectionForms.GroupLabel(form), (IReadOnlyList<LibraryExportEntry>)entries[(null, form)].ToArray())));
    }

    private IEnumerable<(string, IReadOnlyList<LibraryExportEntry>)> MaterialGroups() => MaterialSelectionViewModel.Categories()
        .Select(c => (c.Label, (IReadOnlyList<LibraryExportEntry>)UserMaterials.All.Where(m => m.Category == c.Value).OrderBy(m => m.Name, NaturalComparer.Instance)
            .Select(m => new LibraryExportEntry(m.Name, string.Join('\n', m.OtherStandards.Prepend(m.MaterialNumber).Prepend(m.Name)), Code: MaterialDisplay.CategoryCode(m.Category))).ToArray()));

    /// <summary>Adds the entries of another library file after a preview.</summary>
    internal Task ImportLibraryAsync(bool sections) => LibraryFileActionAsync(async () =>
    {
        if (_dialogs is null || !(sections ? CanSaveSections : CanSaveMaterials)) return null;
        string title = Format(Strings.LibraryImportTitle, Noun(sections));
        if (await _dialogs.PickLibraryCopyAsync(title, FileState(sections).File!.Directory) is not { } path) return null;
        string source = Path.GetFileName(path);
        if (sections)
        {
            var (candidates, failure) = await _services.Sections.ReadImportAsync(path);
            return candidates is null ? Failed(ImportRefusal(failure!, true)) : await ImportSectionsAsync(title, source, candidates);
        }
        else
        {
            var (candidates, failure) = await _services.Materials.ReadImportAsync(path);
            if (candidates is null) return Failed(ImportRefusal(failure!, false));
            return await ImportAsync(LibraryExchange.Plan(candidates, UserMaterials), () => UserMaterials.All, title, source, 0, false,
                (changes, _) => _services.Materials.ImportAsync(changes));
        }
    });

    /// <summary>
    /// Adds the sections of several drawings after one preview. A drawing with exactly one complete profile is taken over by
    /// itself; every other one is listed with its reason and is imported on its own page as before.
    /// </summary>
    internal Task ImportDrawingsAsync() => LibraryFileActionAsync(async () =>
    {
        if (_dialogs is null || !CanSaveSections) return null;
        var files = await _dialogs.PickDrawingsAsync();
        if (files.Count == 0) return null;
        var candidates = new List<LibraryImportCandidate<SectionLibraryEntry>>();
        try { foreach (var file in files) candidates.Add(await ReadDrawingAsync(file)); }
        finally { foreach (var file in files) file.Dispose(); }
        return await ImportSectionsAsync(Strings.LibraryImportDrawingsTitle,
            files.Count == 1 ? files[0].Name : Format(Strings.LibraryImportDrawings, files.Count), candidates);
    });

    private static async Task<LibraryImportCandidate<SectionLibraryEntry>> ReadDrawingAsync(IStorageFile file)
    {
        string name = Path.GetFileNameWithoutExtension(file.Name).Trim() is { Length: > 0 } given ? given : file.Name;
        // The page of the import without its view: the same reading, selection, checks and orientation.
        var page = new CadImportWorkspaceViewModel();
        try
        {
            ImportedSection? section = null;
            page.Adopt = imported => section = imported;
            await page.OpenFileAsync(file);
            await page.WhenIdleAsync();
            page.ApplyCommand.Execute(null);
            return section is null ? new(name, null, Strings.LibraryImportDrawingUnclear)
                : new(name, new(name, section.Section), Caution: page.UnitHint);
        }
        finally { page.Discard(); }
    }

    private Task<FileActionOutcome?> ImportSectionsAsync(string title, string source, IReadOnlyList<LibraryImportCandidate<SectionLibraryEntry>> candidates) =>
        ImportAsync(LibraryExchange.Plan(candidates, UserSections), () => UserSections.All, title, source,
            candidates.Select(c => c.Entry?.GroupName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Count(), true, _services.Sections.ImportAsync);

    private async Task<FileActionOutcome?> ImportAsync<T>(LibraryImportPlan<T> plan, Func<IReadOnlyList<T>> library, string title, string source, int groups,
        bool sections, Func<IReadOnlyList<LibraryImportChange<T>>, bool, Task<LibraryMutationResult>> import) where T : class
    {
        if (plan.Items.Count == 0) return Failed(Strings.LibraryImportEmpty);
        string? notice = null; bool withGroups = true;
        while (true)
        {
            var model = LibraryImportModel.Of(plan, title, source, notice, groups);
            model.WithGroups = withGroups;
            if (!await _dialogs!.ConfirmLibraryImportAsync(model) || !model.CanImport) return null;
            withGroups = model.WithGroups;
            var changes = plan.Changes();
            var result = await import(changes, groups > 0 && withGroups);
            if (result.Succeeded) return Done(Format(Strings.LibraryImportDone, Entries(changes.Count, sections)));
            // Another window changed the library during the preview: nothing was written, and the conflicts are shown as they are now.
            if (result.Conflict is not (LibraryConflictKind.AlreadyExists or LibraryConflictKind.OriginalChanged or LibraryConflictKind.OriginalMissing))
                return Failed(Describe(result, UnavailableText(sections)));
            plan.Compare(library());
            notice = Strings.LibraryImportChanged;
        }
    }

    private static string ImportRefusal(LibraryFailure failure, bool sections) => failure.Kind switch
    {
        LibraryFailureKind.Damaged => Strings.LibraryImportDamaged,
        LibraryFailureKind.ForeignFormat => Format(Strings.LibraryRestoreForeign, Noun(sections)),
        LibraryFailureKind.NewerVersion => Strings.LibraryImportNewer,
        _ => Strings.LibraryRestoreUnreadable
    };
}
