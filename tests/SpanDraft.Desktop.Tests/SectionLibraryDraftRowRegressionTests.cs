using Avalonia.Controls;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class SectionLibraryDraftRowRegressionTests
{
    private static Length Mm(double n) => Length.FromMillimeters(n);
    private static SectionDefinitionInput Field(SectionDefinitionViewModel vm, string key) => vm.Parameters.Single(p => p.Key == key);
    private static void Set(SectionDefinitionViewModel vm, string key, string text)
    {
        Field(vm, key).PendingText = text;
        Assert.True(Field(vm, key).Commit());
    }
    private static void Name(SectionDefinitionViewModel vm, string name)
    {
        vm.BeginNameEdit(); vm.PendingName = name; Assert.True(vm.CommitName());
    }
    private static async Task<(MainWindowViewModel Main, SectionLibraryViewModel List)> Open(params SectionLibraryEntry[] entries)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs { DiscardDraft = true },
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        foreach (var e in entries) Assert.Null(await main.SaveSectionAsync(e));
        main.OpenLibrary(true);
        var list = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);
        return (main, list);
    }
    private static (string?, string?, string?, string?) Values(SectionListRow r) => (r.Iy, r.Wy, r.Iz, r.Wz);
    private static (string?, string?, string?, string?) Expected(ISectionDefinition section, ResultPresentationOptions options)
    {
        var model = SectionPropertyModel.Of(section);
        var (y,z) = model.ListAxes;
        string? F(double? n, QuantityKind k) => n is not { } v ? null : model.IsGiven
            ? QuantityFormatter.FormatInputNumber(v, options.Profile[k], options)
            : QuantityFormatter.FormatResultNumber(v, k, options);
        return (F(y?.Inertia, QuantityKind.SecondMomentOfArea), F(y?.ModulusMin, QuantityKind.SectionModulus),
            F(z?.Inertia, QuantityKind.SecondMomentOfArea), F(z?.ModulusMin, QuantityKind.SectionModulus));
    }
    private static (string Block, string Key)[] Positions(SectionLibraryViewModel list) => list.Rows.Select(r => (r.BlockKey,r.EntryKey)).ToArray();
    private static SectionListRow Draft(SectionLibraryViewModel list) => Assert.Single(list.Rows, r => r.IsDraft);

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void NewDraftUsesLiveValuesWithAnUnchangedCustomNameAndRemainsAtItsStartingPosition(string language)
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        RunOnDispatcher(async () =>
        {
            var (main, list) = await Open(new SectionLibraryEntry("Existing", new CircleSectionGeometry(Mm(50))));
            list.StartNew(SectionEditorType.Rectangle);
            var vm = Assert.IsType<SectionDefinitionViewModel>(list.Editor);
            try
            {
                var anchor = Draft(list).BlockKey;
                var positions = Positions(list);
                Assert.True(Array.FindIndex(positions, p => p.Block == anchor) < Array.FindIndex(positions, p => p.Block == "shape:Circle"));
                Assert.Equal(((string?, string?, string?, string?))(null,null,null,null), Values(Draft(list)));
                Name(vm,"Customer profile");
                Set(vm,"b","60"); Set(vm,"h","100");
                Assert.Equal("Customer profile", Draft(list).DisplayName);
                var first = Values(Draft(list));
                Assert.Equal(Expected(new RectangleSectionGeometry(Mm(60),Mm(100)),list.Presentation),first);
                Field(vm,"h").PendingText = "120";
                Assert.Equal(Expected(new RectangleSectionGeometry(Mm(60),Mm(120)),list.Presentation),Values(Draft(list)));
                Assert.NotEqual(first,Values(Draft(list)));
                Field(vm,"h").PendingText = "abc";
                Assert.Equal(((string?, string?, string?, string?))(null,null,null,null),Values(Draft(list)));
                Assert.True(list.ShowLastValidCaption);
                Assert.True(vm.SetFavorite(true));
                Assert.True(vm.SetGroupTarget(new SectionGroupTarget.New("Customer group")));
                vm.SelectForm(SectionEditorType.Angle);
                Assert.Equal(SectionEditorType.Angle,Draft(list).IconType);
                Assert.Equal(((string?, string?, string?, string?))(null,null,null,null),Values(Draft(list)));
                Assert.Equal(positions,Positions(list));
                Assert.Equal(anchor,Draft(list).BlockKey);
                Assert.Same(Draft(list),list.SelectedRow);
                Assert.Single(main.UserSections.All);
                Assert.Empty(main.UserSections.Groups);
                Assert.True(await list.TryLeaveEditAsync());
                Assert.DoesNotContain(list.Rows,r=>r.IsDraft);
                Assert.Single(main.UserSections.All);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void EditingAFavoriteProjectsBothRowsWithoutChangingStoredIdentityOrMembership()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main,list) = await Open(new SectionLibraryEntry("A",new RectangleSectionGeometry(Mm(60),Mm(100))),
                new SectionLibraryEntry("B",new RectangleSectionGeometry(Mm(50),Mm(80))));
            var original = main.UserSections.Find("A")!;
            Assert.Null(await main.SetSectionFavoriteAsync(original,true));
            original = main.UserSections.Find("A")!;
            foreach(var header in list.Rows.Where(r=>r.IsHeader&&!r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);
            list.SelectedRow = list.Rows.First(r=>r.EntryKey=="library:A" && r.BlockKey=="shape:Rectangle");
            var before = Positions(list);
            main.EditTemplate(original);
            var vm = list.Editor!;
            try
            {
                Name(vm,"ZZ profile");
                Field(vm,"h").PendingText="120";
                Assert.True(vm.SetFavorite(false));
                Assert.Equal(before,Positions(list));
                var twins=list.Rows.Where(r=>r.EntryKey=="library:A").ToArray();
                Assert.Equal(2,twins.Length);
                foreach(var row in twins)
                {
                    Assert.False(row.IsDraft);
                    Assert.Same(original,row.Choice!.Entry);
                    Assert.Equal("ZZ profile",row.DisplayName);
                    Assert.Equal(Strings.EditingInProgress,row.Second);
                    Assert.False(row.IsFavorite);
                    Assert.Equal(Expected(new RectangleSectionGeometry(Mm(60),Mm(120)),list.Presentation),Values(row));
                }
                Assert.Same(original,main.UserSections.Find("A"));
                Assert.Null(main.UserSections.Find("ZZ profile"));
                Assert.True(original.IsFavorite);
                Assert.True(vm.Undo());
                Assert.All(list.Rows.Where(r=>r.EntryKey=="library:A"),r=>Assert.True(r.IsFavorite));
                Assert.True(vm.Redo());
                Assert.All(list.Rows.Where(r=>r.EntryKey=="library:A"),r=>Assert.False(r.IsFavorite));
                Assert.True(await vm.ConfirmAsync());
                Assert.False(list.IsEditing);
                Assert.Null(main.UserSections.Find("A"));
                Assert.Equal("ZZ profile",list.Selected!.Entry.Name);
                Assert.False(list.Selected.Entry.IsFavorite);
                Assert.Equal(new[]{"B","ZZ profile"},list.Rows.Where(r=>r.BlockKey=="shape:Rectangle"&&!r.IsHeader).Select(r=>r.Choice!.Entry.Name).ToArray());
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void DuplicatedEntryIsASeparateUnstoredRowAndUsesTheSameValuesAsTheSource()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main,list)=await Open(new SectionLibraryEntry("Original",new RectangleSectionGeometry(Mm(60),Mm(100))));
            var original=main.UserSections.Find("Original")!;
            main.EditTemplate(original,copy:true);
            var vm=list.Editor!;
            try
            {
                var draft=Draft(list);
                Assert.Null(draft.Choice);
                Assert.Equal(Values(list.Rows.Single(r=>r.EntryKey=="library:Original")),Values(draft));
                Assert.Same(draft,list.SelectedRow);
                Assert.Single(main.UserSections.All);
                Assert.True(await list.TryLeaveEditAsync());
                Assert.Same(original,main.UserSections.Find("Original"));
                Assert.DoesNotContain(list.Rows,r=>r.IsDraft);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void WideProductionListKeepsSelectionAndShowsValuesAfterTypingIntoTheRealMask()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (main,list)=await Open();
            list.StartNew(SectionEditorType.Rectangle);
            var vm=list.Editor!;
            var view=new SectionLibraryView { DataContext=list };
            var window=new Window { Content=view };
            window.Show();
            try
            {
                void Layout()=>ArrangeSection(window,1680,800);
                Layout();
                Assert.True(list.ShowValueColumns);
                var entries=Assert.Single(view.GetVisualDescendants().OfType<ListBox>(),c=>c.Name=="SectionEntries");
                TextBox Box(string key)=>Assert.Single(view.GetVisualDescendants().OfType<TextBox>(),b=>b.IsEffectivelyVisible && b.DataContext is SectionDefinitionInput field && field.Key==key);
                Assert.True(Box("b").Focus()); Box("b").Text="60";
                Assert.True(Box("h").Focus()); Box("h").Text="100";
                Layout();
                var row=Draft(list);
                Assert.Equal(Expected(new RectangleSectionGeometry(Mm(60),Mm(100)),list.Presentation),Values(row));
                Assert.Same(row,list.SelectedRow);
                Assert.Same(row,entries.SelectedItem);
                Assert.Empty(main.UserSections.All);
                var container=Assert.Single(entries.GetRealizedContainers().OfType<ListBoxItem>(),c=>ReferenceEquals(c.DataContext,row));
                var texts=container.GetVisualDescendants().OfType<TextBlock>().Where(t=>t.IsEffectivelyVisible).Select(t=>t.Text).ToArray();
                foreach(var value in new[]{row.Iy,row.Wy,row.Iz,row.Wz}) { Assert.NotNull(value); Assert.Contains(value,texts); }
            }
            finally { vm.CancelErrorReveal(); window.Close(); }
        });
    }

    private static (string?, string?, string?, string?) NoValues => (null, null, null, null);

    [Fact]
    public void UndoAndRedoOfNameFormAndDimensionsFollowIntoTheDraftRow()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (_, list) = await Open();
            list.StartNew(SectionEditorType.Rectangle);
            var vm = list.Editor!;
            try
            {
                Set(vm, "b", "60"); Set(vm, "h", "100");
                var automatic = Draft(list);
                Set(vm, "h", "120");
                var taller = Values(Draft(list));
                Assert.NotNull(taller.Item1);
                Assert.NotEqual(Values(automatic), taller);
                Assert.True(vm.Undo());
                Assert.Equal((automatic.DisplayName, Values(automatic)), (Draft(list).DisplayName, Values(Draft(list))));
                Assert.True(vm.Redo());
                Assert.Equal(taller, Values(Draft(list)));
                Name(vm, "Named");
                Assert.True(vm.Undo());
                Assert.Equal(vm.DisplayName.Replace(' ', '\u00a0'), Draft(list).DisplayName.Replace(' ', '\u00a0'));
                Assert.NotEqual("Named", Draft(list).DisplayName);
                Assert.True(vm.Redo());
                Assert.Equal("Named", Draft(list).DisplayName);
                vm.SelectForm(SectionEditorType.Circle);
                Assert.Equal(SectionEditorType.Circle, Draft(list).IconType);
                Assert.True(vm.Undo());
                Assert.Equal((SectionEditorType.Rectangle, taller), (Draft(list).IconType, Values(Draft(list))));
                Assert.Same(Draft(list), list.SelectedRow);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Theory]
    [InlineData(ManualAxisConfiguration.YZ, true, true)]
    [InlineData(ManualAxisConfiguration.Y, true, false)]
    [InlineData(ManualAxisConfiguration.UV, false, false)]
    public void CustomProfilesShowOnlyTheirDefinedReferenceAxes(ManualAxisConfiguration configuration, bool y, bool z)
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (_, list) = await Open();
            list.StartNew(SectionEditorType.Manual);
            var vm = list.Editor!;
            try
            {
                vm.Configuration = vm.Configurations.Single(c => c.Value == configuration);
                var keys = vm.Parameters.Select(p => p.Key).ToArray();
                foreach (var key in keys.SkipLast(1)) Set(vm, key, "100");
                Assert.Equal(NoValues, Values(Draft(list)));
                Set(vm, keys[^1], "100");
                var row = Draft(list);
                Assert.Equal((y, y, z, z), (row.Iy is not null, row.Wy is not null, row.Iz is not null, row.Wz is not null));
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void AFailedSaveAndAChangedOriginalKeepTheDraftRows()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var files = new Files();
            var main = new MainWindowViewModel(files: files, dialogs: new Dialogs { DiscardDraft = true },
                services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
            await main.Services.InitializeAsync();
            Assert.Null(await main.SaveSectionAsync(new("A", new RectangleSectionGeometry(Mm(60), Mm(100)))));
            main.OpenLibrary(true);
            var list = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
            var original = main.UserSections.Find("A")!;
            main.EditTemplate(original);
            var vm = list.Editor!;
            try
            {
                Set(vm, "h", "120");
                var expected = Expected(new RectangleSectionGeometry(Mm(60), Mm(120)), list.Presentation);
                var positions = Positions(list);
                files.FailWritePath = "sections";
                Assert.False(await vm.ConfirmAsync());
                Assert.Equal(positions, Positions(list));
                Assert.Equal(expected, Values(list.SelectedRow!));
                Assert.Same(original, main.UserSections.Find("A"));
                files.FailWritePath = null;
                Assert.Null(await main.SetSectionFavoriteAsync(original, true));
                var changed = main.UserSections.Find("A");
                Assert.False(await vm.ConfirmAsync());
                Assert.Same(changed, main.UserSections.Find("A"));
                Assert.All(list.Rows.Where(r => r.EntryKey == "library:A"), r => Assert.Equal(expected, Values(r)));
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void TypingReplacesOnlyTheDraftRowAndAnUnchangedDisplayPublishesNothing()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var (_, list) = await Open(new SectionLibraryEntry("Existing", new RectangleSectionGeometry(Mm(50), Mm(80))));
            list.StartNew(SectionEditorType.Rectangle);
            var vm = list.Editor!;
            try
            {
                Set(vm, "b", "60"); Set(vm, "h", "100");
                var before = list.Rows.ToArray();
                int published = 0;
                list.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SectionLibraryViewModel.Rows)) published++; };
                Field(vm, "h").PendingText = "100";
                Assert.True(vm.SetGroupTarget(new SectionGroupTarget.New("Later")));
                Assert.Equal(0, published);
                Field(vm, "h").PendingText = "120";
                Assert.Equal(1, published);
                Assert.Equal(before.Length, list.Rows.Count);
                for (int i = 0; i < before.Length; i++)
                    if (before[i].IsDraft) Assert.NotSame(before[i], list.Rows[i]);
                    else Assert.Same(before[i], list.Rows[i]);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }

    [Fact]
    public void TheProjectEditorInputsDoNotRebuildTheLibraryList()
    {
        using var env = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var files = new Files();
            var main = new MainWindowViewModel(services: TestServices.Create(sectionStore: new(files, "sections")));
            main.NewCommand.Execute(null);
            await main.Services.InitializeAsync();
            main.Setup.ChangeSectionCommand.Execute(null);
            var vm = main.Setup.Definition!;
            var list = Assert.IsType<SectionLibraryViewModel>(vm.Host);
            try
            {
                var rows = list.Rows;
                vm.SelectForm(SectionEditorType.Rectangle);
                Set(vm, "b", "60"); Set(vm, "h", "100"); Name(vm, "Segment profile");
                Assert.Same(rows, list.Rows);
            }
            finally { vm.CancelErrorReveal(); }
        });
    }
}
