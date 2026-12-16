using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class SectionEditorPackage2PreviewTests
{
    private static async Task<SectionLibraryViewModel> OpenAsync()
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        main.OpenLibrary(true);
        return Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
    }

    private static void Set(SectionDefinitionViewModel vm, string key, string text)
    {
        var field = vm.Parameters.Single(p => p.Key == key);
        field.PendingText = text;
        Assert.True(field.Commit());
    }

    [Fact]
    public async Task ANewFormCannotShowThePreviousFormsProperties()
    {
        using var culture = new UiCultureScope("en-US");
        var library = await OpenAsync();
        library.StartNew(SectionEditorType.ISection);
        var vm = Assert.IsType<SectionDefinitionViewModel>(library.Editor);
        foreach (var (key, text) in new[] { ("h", "100"), ("b", "60"), ("tw", "5"), ("tf", "8"), ("r", "0") }) Set(vm, key, text);
        Assert.NotNull(vm.DraftSection);
        Assert.True(library.ShowDetailValues);
        vm.SelectForm(SectionEditorType.Rectangle);
        Assert.Null(vm.DraftSection);
        Assert.Equal(SectionEditorType.Rectangle, library.DetailGeometry!.Type);
        Assert.Null(library.DetailProperties);
        Assert.False(library.ShowDetailValues);
        Assert.False(library.ShowLastValidCaption);
        Set(vm, "b", "30");
        Assert.False(library.ShowDetailValues);
        Set(vm, "h", "40");
        Assert.IsType<RectangleSectionGeometry>(vm.DraftSection);
        Assert.True(library.ShowDetailValues);
        vm.SelectForm(SectionEditorType.ISection);
        Assert.IsType<ISectionGeometry>(vm.DraftSection);
        Assert.Equal(SectionEditorType.ISection, library.DetailGeometry!.Type);
        Assert.True(library.ShowDetailValues);
    }

    [Fact]
    public async Task InvalidInputKeepsTheLastValidSketchAndValuesOfTheSameForm()
    {
        using var culture = new UiCultureScope("en-US");
        var library = await OpenAsync();
        library.StartNew(SectionEditorType.Rectangle);
        var vm = Assert.IsType<SectionDefinitionViewModel>(library.Editor);
        Set(vm, "b", "60"); Set(vm, "h", "100");
        var area = library.DetailProperties!.Area;
        var h = vm.Parameters.Single(p => p.Key == "h");
        h.PendingText = "120";
        var updated = library.DetailProperties!.Area;
        Assert.NotEqual(area, updated);
        h.PendingText = "7x";
        Assert.Null(vm.DraftSection);
        Assert.True(library.ShowLastValidCaption);
        Assert.Equal(updated, library.DetailProperties!.Area);
        Assert.Equal(Length.FromMillimeters(120).Meters, library.DetailGeometry!.Dimensions["h"].Value);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
    }
}
