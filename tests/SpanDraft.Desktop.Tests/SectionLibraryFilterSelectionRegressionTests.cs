using Avalonia.Controls;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class SectionLibraryFilterSelectionRegressionTests
{
    private static Length Mm(double n) => Length.FromMillimeters(n);
    private static RectangleSectionGeometry Rectangle => new(Mm(60), Mm(100));
    private static async Task<(MainWindowViewModel Main, SectionLibraryViewModel List, Dialogs Dialogs)> Open()
    {
        var files = new Files(); var dialogs = new Dialogs { DiscardDraft = true };
        var main = new MainWindowViewModel(files: files, dialogs: dialogs,
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        Assert.Null(await main.SaveSectionAsync(new("Alpha", Rectangle)));
        Assert.Null(await main.SaveSectionAsync(new("Beta", new CircleSectionGeometry(Mm(40)))));
        main.OpenLibrary(true);
        var list = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        Expand(list);
        return (main, list, dialogs);
    }
    private static void Expand(SectionLibraryViewModel list)
    {
        foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded && r.Collapsible).ToArray()) list.ToggleBlock(header.BlockKey);
    }
    private static SectionListRow Row(SectionLibraryViewModel list, string key, string? block = null) =>
        list.Rows.First(r => !r.IsHeader && r.EntryKey == key && (block is null || r.BlockKey == block));
    private static void Set(SectionDefinitionViewModel vm, string key, string text)
    {
        var field = vm.Parameters.Single(p => p.Key == key);
        field.PendingText = text; Assert.True(field.Commit());
    }
    private static void Name(SectionDefinitionViewModel vm, string name)
    {
        vm.BeginNameEdit(); vm.PendingName = name; Assert.True(vm.CommitName());
    }
    private static void Filter(SectionLibraryViewModel list, string? key) =>
        list.SelectedGroupFilter = list.GroupFilters.Single(f => f.Key == key);
    private static void Selected(SectionLibraryViewModel list, string key, string block)
    {
        var row = Row(list, key, block);
        Assert.Same(row, list.SelectedRow);
        Assert.True(list.Rows.Single(r => r.IsHeader && r.BlockKey == block).Expanded);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SearchAndFilterKeepOnlyTheNecessaryDraftException(bool creating)
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, _) = await Open();
            list.SelectedRow = Row(list, "library:Alpha");
            if (creating) list.StartNew(SectionEditorType.Rectangle); else main.EditTemplate(list.Selected!.Entry);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            var key = creating ? "draft" : "library:Alpha";
            const string block = "shape:Rectangle";
            try
            {
                list.Search = "Beta";
                Selected(list, key, block);
                Assert.Equal("Beta", Assert.Single(list.Entries).Entry.Name);
                Assert.Equal("Beta", list.Search);
                Filter(list, "shape:Circle");
                Selected(list, key, block);
                Assert.Equal("shape:Circle", list.SelectedGroupFilter.Key);
                Assert.Equal("Beta", Assert.Single(list.Entries).Entry.Name);
                list.Search = "no match";
                Selected(list, key, block);
                Assert.Empty(list.Entries);
                Assert.Null(list.ListHint);
                Assert.DoesNotContain(list.Rows, r => r.EntryKey == "library:Beta");
                list.ToggleBlock(block);
                Selected(list, key, block);
                Assert.Same(vm, list.Editor);
                Assert.Equal(string.Format(Strings.SectionLibraryFilteredCount, 0, 2), list.CountText);
                Assert.True(await list.TryLeaveEditAsync());
                Assert.Null(list.SelectedRow);
                Assert.Equal("no match", list.Search);
                Assert.Equal("shape:Circle", list.SelectedGroupFilter.Key);
                Assert.DoesNotContain(list.Rows, r => r.HasDraftPresentation);
                Assert.Equal(2, main.UserSections.All.Count);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SavingUnderFavoritesFilterRevealsNonFavoriteButKeepsMatchingFavorite(bool favorite)
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, _) = await Open();
            Assert.Null(await main.SetSectionFavoriteAsync(main.UserSections.Find("Alpha")!, true));
            Filter(list, "favorites");
            if (list.IsExpanded("favorites")) list.ToggleBlock("favorites");
            list.StartNew(SectionEditorType.Circle);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            try
            {
                Set(vm, "d", "80"); Name(vm, "Gamma");
                if (favorite) Assert.True(vm.SetFavorite(true));
                Assert.True(await vm.ConfirmAsync());
                Assert.False(list.IsEditing);
                Assert.Equal(favorite ? "favorites" : null, list.SelectedGroupFilter.Key);
                Selected(list, "library:Gamma", favorite ? "favorites" : "shape:Circle");
                Assert.Equal(favorite, main.UserSections.Find("Gamma")!.IsFavorite);
                Assert.DoesNotContain(list.Rows, r => r.HasDraftPresentation);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void SaveResetsOnlySearchOrGroupFilterThatWouldHideTheResult()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, _) = await Open();
            list.Search = "Alpha"; Filter(list, "shape:Rectangle");
            list.SelectedRow = Row(list, "library:Alpha"); main.EditTemplate(list.Selected!.Entry);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            try
            {
                Name(vm, "Gamma");
                Assert.True(await vm.ConfirmAsync());
                Assert.Equal("", list.Search);
                Assert.Equal("shape:Rectangle", list.SelectedGroupFilter.Key);
                Selected(list, "library:Gamma", "shape:Rectangle");
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void CancellingANewDraftRestoresThePreviouslySelectedFavoriteRepresentation()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, _) = await Open();
            Assert.Null(await main.SetSectionFavoriteAsync(main.UserSections.Find("Alpha")!, true));
            Expand(list);
            list.SelectedRow = Row(list, "library:Alpha", "favorites");
            list.StartNew(SectionEditorType.Circle);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            try
            {
                Set(vm, "d", "80");
                Assert.True(await list.TryLeaveEditAsync());
                Selected(list, "library:Alpha", "favorites");
                Assert.Equal(2, main.UserSections.All.Count);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void ActualFilterAndListControlsKeepTheDraftSelectedOnRefusalAndSelectTheRequestedRowOnAcceptance()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, dialogs) = await Open();
            list.SelectedRow = Row(list, "library:Alpha"); main.EditTemplate(list.Selected!.Entry);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            var view = new SectionLibraryView { DataContext = list };
            var window = new Window { Content = view }; window.Show();
            try
            {
                void Layout() => ArrangeSection(window, 1300, 800);
                Layout(); Set(vm, "h", "120");
                var picker = Assert.Single(view.GetVisualDescendants().OfType<ComboBox>(), c => c.Name == "GroupFilter");
                var search = Assert.Single(view.GetVisualDescendants().OfType<TextBox>(), c => c.Name == "Search");
                var entries = Assert.Single(view.GetVisualDescendants().OfType<ListBox>(), c => c.Name == "SectionEntries");
                picker.SelectedItem = picker.Items.Cast<SectionGroupFilter>().Single(f => f.Key == "shape:Circle");
                search.Text = "Beta"; Layout();
                Assert.Equal("shape:Circle", list.SelectedGroupFilter.Key);
                Assert.Same(list.SelectedGroupFilter, picker.SelectedItem);
                Assert.Equal("Beta", list.Search);
                Selected(list, "library:Alpha", "shape:Rectangle");
                Assert.Same(list.SelectedRow, entries.SelectedItem);
                dialogs.DiscardDraft = false;
                entries.SelectedItem = Row(list, "library:Beta"); Layout();
                Assert.Single(dialogs.DraftQuestions);
                Assert.Same(vm, list.Editor);
                Assert.Same(list.SelectedRow, entries.SelectedItem);
                Selected(list, "library:Alpha", "shape:Rectangle");
                Assert.Equal(.12, vm.Parameters.Single(p => p.Key == "h").ConfirmedValue!.Value, 12);
                dialogs.DiscardDraft = true;
                entries.SelectedItem = Row(list, "library:Beta"); Layout();
                Assert.Equal(2, dialogs.DraftQuestions.Count);
                Assert.False(list.IsEditing);
                Selected(list, "library:Beta", "shape:Circle");
                Assert.Same(list.SelectedRow, entries.SelectedItem);
                Assert.Equal("Beta", list.Search);
                Assert.Equal("shape:Circle", list.SelectedGroupFilter.Key);
            }
            finally { vm.CancelErrorReveal(); window.Close(); }
        });
    }

    [Fact]
    public void ProjectEditorSelectingTheOtherFavoriteRepresentationDoesNotReloadTheTemplate()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var files = new Files();
            var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
                services: TestServices.Create(sectionStore: new(files, "sections")));
            await main.Services.InitializeAsync();
            Assert.Null(await main.SaveSectionAsync(new("Alpha", Rectangle)));
            Assert.Null(await main.SetSectionFavoriteAsync(main.UserSections.Find("Alpha")!, true));
            main.NewCommand.Execute(null); main.Setup.ShowSections();
            var vm = Assert.IsType<SectionDefinitionViewModel>(main.Setup.Definition);
            var list = Assert.IsType<SectionLibraryViewModel>(vm.Host);
            try
            {
                Expand(list);
                list.SelectedRow = Row(list, "library:Alpha", "favorites");
                Set(vm, "h", "120");
                var draft = vm.DraftSection;
                list.SelectedRow = Row(list, "library:Alpha", "shape:Rectangle");
                Assert.Equal(.12, vm.Parameters.Single(p => p.Key == "h").ConfirmedValue!.Value, 12);
                Assert.Same(draft, vm.DraftSection);
                Selected(list, "library:Alpha", "shape:Rectangle");
                list.Search = "no match";
                Assert.Null(list.SelectedRow);
                Assert.Same(draft, vm.DraftSection);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    private static void Listed(SectionLibraryViewModel list) =>
        Assert.True(list.SelectedRow is null || list.Rows.Any(r => ReferenceEquals(r, list.SelectedRow)));

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void WhileTheDiscardQuestionIsOpenTheTargetMayVanishAndFurtherRequestsAreIgnored(bool accept, bool remove)
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, dialogs) = await Open();
            Assert.Null(await main.SaveSectionAsync(new("Gamma", new CircleSectionGeometry(Mm(50)))));
            Expand(list);
            list.SelectedRow = Row(list, "library:Alpha"); main.EditTemplate(list.Selected!.Entry);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            var view = new SectionLibraryView { DataContext = list };
            var window = new Window { Content = view }; window.Show();
            var answer = new TaskCompletionSource<bool>();
            dialogs.DiscardHook = () => answer.Task;
            try
            {
                void Layout() => ArrangeSection(window, 1300, 800);
                Layout(); Set(vm, "h", "120");
                var entries = Assert.Single(view.GetVisualDescendants().OfType<ListBox>(), c => c.Name == "SectionEntries");
                entries.SelectedItem = Row(list, "library:Beta"); Layout();
                Assert.Same(list.SelectedRow, entries.SelectedItem);
                Selected(list, "library:Alpha", "shape:Rectangle");
                var pending = list.SelectionSwitch;
                Assert.False(pending.IsCompleted);

                entries.SelectedItem = Row(list, "library:Gamma"); Layout();
                Assert.Same(pending, list.SelectionSwitch);    // the first request stays the one that decides
                Assert.False(await list.TryLeaveEditAsync());
                Assert.False(await main.CloseLibraryAsync());
                Assert.Single(dialogs.DraftQuestions);
                Selected(list, "library:Alpha", "shape:Rectangle");

                if (remove) Assert.Equal(SpanDraft.Desktop.Services.LibraryMutationOutcome.Committed,
                    (await main.Services.Sections.DeleteAsync(main.UserSections.Find("Beta")!)).Outcome);
                else list.Search = "Alpha";              // no longer lists Beta
                Layout();
                answer.SetResult(accept);
                await list.SelectionSwitch; Layout();

                Assert.Single(dialogs.DraftQuestions);
                Listed(list);
                Selected(list, "library:Alpha", "shape:Rectangle");
                Assert.Same(list.SelectedRow, entries.SelectedItem);
                Assert.Equal(accept, !list.IsEditing);
                if (!accept)
                {
                    Assert.Same(vm, list.Editor);
                    Assert.Equal(.12, vm.Parameters.Single(p => p.Key == "h").ConfirmedValue!.Value, 12);
                }
            }
            finally { vm.CancelErrorReveal(); window.Close(); }
        });
    }

    [Fact]
    public void ALateAnswerDoesNotSwitchAfterTheSessionHasAlreadyEnded()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, dialogs) = await Open();
            list.SelectedRow = Row(list, "library:Alpha"); main.EditTemplate(list.Selected!.Entry);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            var answer = new TaskCompletionSource<bool>();
            dialogs.DiscardHook = () => answer.Task;
            try
            {
                Set(vm, "h", "120");
                list.SelectedRow = Row(list, "library:Beta");
                list.DetachEditor(null);
                answer.SetResult(true);
                await list.SelectionSwitch;
                Selected(list, "library:Alpha", "shape:Rectangle");
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void ARemovedOriginalAndItsGroupLeaveTheDraftListedAndTheSaveInConflict()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, _) = await Open();
            Assert.Null(await main.AssignSectionGroupAsync(main.UserSections.Find("Alpha")!, new SpanDraft.Desktop.Libraries.SectionGroupTarget.New("Own")));
            Expand(list);
            list.SelectedRow = Row(list, "library:Alpha"); main.EditTemplate(list.Selected!.Entry);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            var original = list.Session!.Original;
            try
            {
                Set(vm, "h", "120");
                Assert.Null(await main.DeleteSectionAsync(main.UserSections.Find("Alpha")!));
                Assert.Null(await main.DeleteSectionGroupAsync(main.UserSections.FindGroup("Own")!));
                list.Search = "no match";
                Selected(list, "library:Alpha", "user:Own");
                Assert.True(list.SelectedRow!.HasDraftPresentation);
                Assert.Null(list.ListHint);
                Assert.Empty(list.Entries);
                Assert.Same(original, list.Session!.Original);
                Assert.Empty(main.UserSections.Groups);
                Assert.False(await vm.ConfirmAsync());
                Assert.True(list.IsEditing);
                Assert.Null(main.UserSections.Find("Alpha"));
                Assert.True(await list.TryLeaveEditAsync());
                Assert.Null(list.SelectedRow);
                Assert.DoesNotContain(list.Rows, r => r.BlockKey == "user:Own");
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Theory]
    [InlineData("favorites", false)]
    [InlineData("shape:Rectangle", false)]
    [InlineData("favorites", true)]
    [InlineData("shape:Rectangle", true)]
    public void AFavoriteEditedOrDuplicatedFromEitherBlockKeepsThatPlaceUnderFilters(string block, bool duplicate)
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, _) = await Open();
            Assert.Null(await main.SetSectionFavoriteAsync(main.UserSections.Find("Alpha")!, true));
            Expand(list);
            list.SelectedRow = Row(list, "library:Alpha", block);
            main.EditTemplate(list.Selected!.Entry, copy: duplicate);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            var key = duplicate ? "draft" : "library:Alpha";
            var anchor = duplicate ? "shape:Rectangle" : block;
            try
            {
                list.Search = "no match";
                Selected(list, key, anchor);
                Assert.Single(list.Rows, r => !r.IsHeader);
                Assert.False(list.Rows.Single(r => r.IsHeader).Collapsible);
                Assert.Equal(1, list.Rows.Single(r => r.IsHeader).Count);
                list.Search = "";
                Filter(list, "shape:Circle");
                Selected(list, key, anchor);
                Assert.True(await list.TryLeaveEditAsync());
                Assert.Null(list.SelectedRow);
                Filter(list, null);
                Assert.Null(list.SelectedRow);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void CancellingASavedProjectSnapshotReturnsToTheSnapshot()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var files = new Files();
            var main = new MainWindowViewModel(files: files, dialogs: new Dialogs { DiscardDraft = true },
                services: TestServices.Create(sectionStore: new(files, "sections")));
            await main.Services.InitializeAsync();
            Assert.Null(await main.SaveSectionAsync(new("Alpha", Rectangle)));
            main.NewCommand.Execute(null); main.Setup.ShowSections();
            var picking = Assert.IsType<SectionLibraryViewModel>(main.Setup.Definition!.Host);
            Expand(picking);
            picking.SelectedRow = Row(picking, "library:Alpha");
            Set(main.Setup.Definition!, "h", "130");
            Assert.True(await main.Setup.Definition!.ConfirmAsync());
            main.OpenLibrary(true, forSelection: true);
            var list = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
            var snapshot = list.Rows.First(r => !r.IsHeader && r.BlockKey == "project");
            list.SelectedRow = snapshot;
            list.CopyCommand.Execute(null);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            try
            {
                list.Search = "no match";
                list.Search = "";
                Assert.True(await list.TryLeaveEditAsync());
                Selected(list, snapshot.EntryKey, "project");
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void MovingAnEntryToAGroupKeepsSearchAndGroupFilter()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (_, list, _) = await Open();
            list.Search = "Alpha"; Filter(list, "shape:Rectangle");
            list.SelectedRow = Row(list, "library:Alpha");
            Assert.True(await list.MoveToGroupAsync(list.Selected!, new SpanDraft.Desktop.Libraries.SectionGroupTarget.New("Own")));
            Assert.Equal("Alpha", list.Search);
            Assert.Null(list.SelectedGroupFilter.Key);   // the filtered shape group no longer exists
            Filter(list, "user:Own");
            Assert.True(await list.MoveToGroupAsync(list.Entries[0], SpanDraft.Desktop.Libraries.SectionGroupTarget.Shape));
            Assert.Equal("Alpha", list.Search);
            Assert.Equal("user:Own", list.SelectedGroupFilter.Key);
            Assert.Null(list.SelectedRow);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SearchEnterTakesAHitAndNeverThePinnedDraftRow(bool accept)
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main, list, dialogs) = await Open();
            list.SelectedRow = Row(list, "library:Alpha"); main.EditTemplate(list.Selected!.Entry);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            var view = new SectionLibraryView { DataContext = list };
            var window = new Window { Content = view }; window.Show();
            var answer = new TaskCompletionSource<bool>();
            dialogs.DiscardHook = () => answer.Task;
            try
            {
                void Layout() => ArrangeSection(window, 1300, 800);
                Layout(); Set(vm, "h", "120");
                var search = Assert.Single(view.GetVisualDescendants().OfType<TextBox>(), c => c.Name == "Search");
                void Enter() => search.RaiseEvent(new Avalonia.Input.KeyEventArgs
                    { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter, Source = search });
                list.Search = "no match"; Layout(); Enter();
                Assert.Empty(dialogs.DraftQuestions);
                list.Search = "Beta"; Layout(); Enter();
                Assert.Single(dialogs.DraftQuestions);
                Selected(list, "library:Alpha", "shape:Rectangle");
                answer.SetResult(accept);
                await list.SelectionSwitch; Layout();
                Selected(list, accept ? "library:Beta" : "library:Alpha", accept ? "shape:Circle" : "shape:Rectangle");
                Assert.Equal(accept, !list.IsEditing);
            }
            finally { vm.CancelErrorReveal(); window.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheDraftBlockIsOpenOnlyForTheSessionUnlessARowInItIsChosen(bool choose)
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (_, list, _) = await Open();
            list.ToggleBlock("shape:Circle");
            list.StartNew(SectionEditorType.Circle);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            try
            {
                Assert.True(list.Rows.Single(r => r.IsHeader && r.BlockKey == "shape:Circle").Expanded);
                if (choose)
                {
                    list.SelectedRow = Row(list, "library:Beta");
                    await list.SelectionSwitch;
                    Selected(list, "library:Beta", "shape:Circle");
                }
                else
                {
                    Assert.True(await list.TryLeaveEditAsync());
                    Assert.False(list.IsExpanded("shape:Circle"));
                }
            }
            finally { vm.CancelErrorReveal(); }
        });
    }
}
