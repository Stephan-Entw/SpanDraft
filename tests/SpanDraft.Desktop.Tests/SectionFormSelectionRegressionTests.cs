using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

// Package 3A: exercise the production view and its actual ComboBoxes, not SelectForm in place of user selection.
[Collection("Avalonia")]
public sealed class SectionFormSelectionRegressionTests
{
    private static readonly (SectionEditorType Type, string Keys)[] Forms =
    [
        (SectionEditorType.Rectangle, "b,h"),
        (SectionEditorType.RectangularHollow, "b,h,t,r"),
        (SectionEditorType.Circle, "d"),
        (SectionEditorType.CircularHollow, "D,t"),
        (SectionEditorType.ISection, "h,b,tw,tf,r"),
        (SectionEditorType.USection, "h,b,tw,tf,r"),
        (SectionEditorType.TSection, "h,b,tw,tf,r"),
        (SectionEditorType.Angle, "b,h,t,r"),
        (SectionEditorType.Manual, "A,IY,WY")
    ];

    private sealed record Page(MainWindowViewModel Main, SectionLibraryViewModel Library,
        SectionDefinitionViewModel Editor, SectionLibraryView View, Window Window)
    {
        public void Layout() => ArrangeSection(Window, 1300, 800);
        public ComboBox ShapePicker() => Assert.Single(View.GetVisualDescendants().OfType<ComboBox>(),
            c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == Strings.SectionFormLabel);
        public TextBox Field(string key) => Assert.Single(View.GetVisualDescendants().OfType<TextBox>(),
            c => c.IsEffectivelyVisible && c.DataContext is SectionDefinitionInput input && input.Key == key);
        public void Choose(SectionEditorType type)
        {
            var picker = ShapePicker();
            // Select from the actual control's Items, not an independently created VM list.
            var items = picker.Items.Cast<SectionDefinitionForm>().ToArray();
            int index = Array.FindIndex(items, f => f.Value == type);
            Assert.True(index >= 0, $"Missing choice: {type}");
            picker.SelectedIndex = index;
            Layout();
        }
        public void Check(SectionEditorType type, string keys)
        {
            Assert.Equal(type, Editor.Type);
            Assert.Equal(type, Assert.IsType<SectionDefinitionForm>(ShapePicker().SelectedItem).Value);
            var visible = View.GetVisualDescendants().OfType<TextBox>()
                .Where(c => c.IsEffectivelyVisible && c.DataContext is SectionDefinitionInput)
                .Select(c => (SectionDefinitionInput)c.DataContext!).ToArray();
            Assert.Equal(keys.Split(',').OrderBy(x => x).ToArray(), visible.Select(f => f.Key).OrderBy(x => x).ToArray());
            // The controls must bind to the live fields, not just carry matching labels.
            foreach (var field in visible)
                Assert.Same(Editor.Parameters.Single(p => p.Key == field.Key), field);
            var drawing = Assert.Single(View.GetVisualDescendants().OfType<SectionPreviewControl>(), c => c.Name == "Drawing");
            if (type == SectionEditorType.Manual)
                Assert.False(drawing.IsEffectivelyVisible);
            else
            {
                Assert.True(drawing.IsEffectivelyVisible);
                Assert.Equal(type, drawing.Geometry!.Type);
                Assert.Equal(type, Library.DetailGeometry!.Type);
            }
        }
        public void Close()
        {
            Editor.CancelErrorReveal();
            Window.Close();
        }
    }

    private static async Task<Page> Open(bool management)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        SectionLibraryViewModel library;
        if (management)
        {
            main.OpenLibrary(true);
            library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
            library.StartNew(SectionEditorType.Rectangle);
        }
        else
        {
            main.NewCommand.Execute(null);
            main.Setup.ShowSections();
            library = Assert.IsType<SectionLibraryViewModel>(main.Setup.Definition!.Host);
        }
        var editor = Assert.IsType<SectionDefinitionViewModel>(library.Editor);
        var view = new SectionLibraryView { DataContext = library };
        var window = new Window { Content = view };
        window.Show();
        var page = new Page(main, library, editor, view, window);
        page.Layout();
        return page;
    }

    [Theory]
    [InlineData(true, "de-DE")]
    [InlineData(true, "en-US")]
    [InlineData(false, "de-DE")]
    [InlineData(false, "en-US")]
    public void ActualFormPickerChangesMaskAndDrawingOnEverySelection(bool management, string language)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        RunOnDispatcher(async () =>
        {
            var page = await Open(management);
            try
            {
                // Forward and backward including the change between parametric and manual panels.
                foreach (var (type, keys) in Forms.Concat(Forms.Reverse()).Concat(Forms))
                {
                    page.Choose(type);
                    page.Check(type, keys);
                    Assert.Null(page.Library.DetailProperties);
                    Dispatcher.UIThread.RunJobs();
                    page.Check(type, keys);
                }
                Assert.Empty(page.Main.UserSections.All);
            }
            finally { page.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PickingAnotherFormIsOneUndoStepAndTheControlFollowsHistory(bool management)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var page = await Open(management);
            try
            {
                page.Choose(SectionEditorType.Rectangle);
                page.Check(SectionEditorType.Rectangle, "b,h");
                bool previousUndo = page.Editor.CanUndo;
                page.Choose(SectionEditorType.RectangularHollow);
                page.Check(SectionEditorType.RectangularHollow, "b,h,t,r");
                Assert.True(page.Editor.Undo());
                page.Layout();
                page.Check(SectionEditorType.Rectangle, "b,h");
                Assert.Equal(previousUndo, page.Editor.CanUndo);
                Assert.True(page.Editor.Redo());
                page.Layout();
                page.Check(SectionEditorType.RectangularHollow, "b,h,t,r");
                Assert.False(page.Editor.CanRedo);
            }
            finally { page.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TypingAndChangingFormsDoesNotConfuseTheNameOrDimensions(bool management)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("en-US");
        RunOnDispatcher(async () =>
        {
            var page = await Open(management);
            try
            {
                page.Choose(SectionEditorType.Rectangle);
                // The name field appears after the pencil is pressed.
                Assert.True(page.Editor.EditNameCommand.CanExecute(null));
                page.Editor.EditNameCommand.Execute(null);
                page.Layout();
                var name = Assert.Single(page.View.GetVisualDescendants().OfType<TextBox>(),
                    c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == Strings.SectionNameLabel);
                Assert.True(name.Focus());
                name.Text = "Customer profile";
                Assert.True(page.Field("h").Focus());
                page.Field("h").Text = "100";
                Assert.True(page.Field("b").Focus());
                page.Field("b").Text = "60";
                Assert.True(page.ShapePicker().Focus());
                page.Choose(SectionEditorType.RectangularHollow);
                page.Check(SectionEditorType.RectangularHollow, "b,h,t,r");
                Assert.Equal("Customer profile", page.Editor.DisplayName);
                Assert.All(page.Editor.Parameters, field => Assert.Equal("", field.PendingText));
                Assert.Null(page.Library.DetailProperties);
                page.Choose(SectionEditorType.Manual);
                page.Check(SectionEditorType.Manual, "A,IY,WY");
                page.Choose(SectionEditorType.Rectangle);
                page.Check(SectionEditorType.Rectangle, "b,h");
                Assert.Equal("100", page.Field("h").Text);
                Assert.Equal("60", page.Field("b").Text);
                Assert.Equal("Customer profile", page.Editor.DisplayName);
                Assert.NotNull(page.Library.DetailProperties);
                Assert.Empty(page.Main.UserSections.All);
            }
            finally { page.Close(); }
        });
    }

    [Fact]
    public void ADelayedCommitFromAnInactiveFieldDoesNotChangeTheActiveDraftOrConfirmOldText()
    {
        using var culture = new UiCultureScope("en-US");
        var vm = new SectionDefinitionViewModel();
        try
        {
            vm.SelectForm(SectionEditorType.Rectangle);
            var oldHeight = vm.Parameters.Single(f => f.Key == "h");
            oldHeight.PendingText = "100";
            vm.SelectForm(SectionEditorType.RectangularHollow);
            Assert.False(vm.CommitInput(oldHeight)); // same path as an obsolete TextBox's LostFocus handler
            Assert.Null(oldHeight.ConfirmedValue);
            Assert.Equal("100", oldHeight.PendingText);
            Assert.All(vm.Parameters, f => Assert.Null(f.ConfirmedValue));
            Assert.Null(vm.DraftSection);
            Assert.True(vm.Undo());
            Assert.Equal(SectionEditorType.Rectangle, vm.Type);
            Assert.Equal("100", vm.Parameters.Single(f => f.Key == "h").PendingText);
        }
        finally { vm.CancelErrorReveal(); }
    }

    [Fact]
    public void LateTextAndFocusEventsOfAnInactiveFieldLeaveTheActiveDraftAlone()
    {
        using var culture = new UiCultureScope("en-US");
        var vm = new SectionDefinitionViewModel();
        try
        {
            vm.SelectForm(SectionEditorType.Rectangle);
            var oldHeight = vm.Parameters.Single(f => f.Key == "h");
            vm.SelectForm(SectionEditorType.RectangularHollow);
            vm.HighlightedParameter = "t";
            var changed = new List<string?>();
            vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            oldHeight.PendingText = "abc";
            var box = new TextBox { DataContext = oldHeight };
            EditorInput.GotFocus(vm, box);
            EditorInput.LostFocus(vm, box);

            Assert.Empty(changed);
            Assert.Equal("t", vm.HighlightedParameter);
            Assert.Null(oldHeight.ConfirmedValue);
            Assert.False(oldHeight.HasError);
        }
        finally { vm.CancelErrorReveal(); }
    }

    [Fact]
    public void WritingTheShownNameBackDoesNotStartANameEdit()
    {
        using var culture = new UiCultureScope("en-US");
        var vm = new SectionDefinitionViewModel();
        try
        {
            vm.SelectForm(SectionEditorType.Rectangle);
            vm.NameText = vm.DisplayName;
            Assert.False(vm.IsEditingName);
            vm.NameText = "Customer profile";
            Assert.True(vm.IsEditingName);
        }
        finally { vm.CancelErrorReveal(); }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void AnEmptyLibraryOffersTheMenuButtonUntilAnEditorIsOpenAndTheShapePickerAsksForAShape(string language)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        RunOnDispatcher(async () =>
        {
            static Button[] HintButtons(Page page)
            {
                page.Layout();
                return page.View.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Name != "NewMenuButton"
                    && AutomationProperties.GetName(b) == page.Library.CreateLabel).ToArray();
            }

            // A new section for a segment: the picker names the next step, and no disabled button competes with it.
            var project = await Open(management: false);
            try
            {
                Assert.Equal(Strings.EmptySectionLibrary, project.Library.ListHint);
                Assert.Empty(HintButtons(project));
                Assert.Null(project.ShapePicker().SelectedItem);
                Assert.Contains(project.ShapePicker().GetVisualDescendants().OfType<TextBlock>(),
                    t => t.IsEffectivelyVisible && t.Text == Strings.SectionFormPlaceholder);
                project.Choose(SectionEditorType.Circle);
                Assert.DoesNotContain(project.ShapePicker().GetVisualDescendants().OfType<TextBlock>(),
                    t => t.IsEffectivelyVisible && t.Text == Strings.SectionFormPlaceholder);
            }
            finally { project.Close(); }

            // The library itself: the button returns, enabled, as soon as the new entry is cancelled.
            var library = await Open(management: true);
            try
            {
                Assert.Empty(HintButtons(library));
                Assert.True(await library.Library.TryLeaveEditAsync());
                Assert.True(Assert.Single(HintButtons(library)).IsEffectivelyEnabled);
            }
            finally { library.Close(); }
        });
    }
}
