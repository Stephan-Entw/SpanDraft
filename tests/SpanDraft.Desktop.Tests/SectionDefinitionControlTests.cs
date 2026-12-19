using static SpanDraft.Tests.DesktopControlEnvironment;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class SectionDefinitionControlTests : SectionDefinitionPrototypeTestSupport
{

    [Fact]
    public async Task HostedDefinitionProtectsActiveLibrarySaveAndReturnsToSetup()
    {
        using var environment=new DesktopControlEnvironment();
        var files=new Files(); var main=new MainWindowViewModel(services: TestServices.Create(sectionStore: new(files,"sections"))); main.NewCommand.Execute(null); await main.Services.InitializeAsync();
        var setup=new ProjectSetupView { DataContext=main.Setup }; var owner=new Window { Content=setup }; owner.Show(); ArrangeSection(owner);
        main.Setup.ShowSections(); var vm=main.Setup.Definition!; vm.SelectForm(SectionEditorType.Circle); Fill(vm);
        var release=new TaskCompletionSource(); var reached=new TaskCompletionSource();
        // Held at the write of the library file itself; its version is written before it, under the same lock.
        files.BeforeWrite=async (path,_,_) => { if (path != "sections") return; reached.SetResult(); await release.Task; };
        var pending=vm.SaveLibraryAsync(); await WaitForCheckpoint(reached.Task,pending);
        try
        {
            Assert.True(main.IsWorkspaceBusy); Assert.False(await main.RequestCloseAsync());
            Assert.Same(setup,owner.Content); Assert.False(main.NewCommand.CanExecute(null));
            vm.CancelCommand.Execute(null); Assert.Same(vm,main.Setup.CurrentStep);
        }
        finally { release.SetResult(); }
        Assert.True(await WaitFor(pending)); vm.CancelCommand.Execute(null);
        Assert.Equal(ProjectSetupPage.Overview,main.Setup.Page); Assert.Single(main.UserSections.All); owner.Close();
    }

}
