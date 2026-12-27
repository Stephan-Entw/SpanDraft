using Avalonia;
using Avalonia.Controls;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The mark of a library entry in the lists of the dialogs, as on the pages: the form of a section or the short category of a
/// material. Without either it only keeps the place.
/// </summary>
public partial class LibraryEntryIcon : UserControl
{
    public static readonly StyledProperty<SectionEditorType?> FormProperty = AvaloniaProperty.Register<LibraryEntryIcon, SectionEditorType?>(nameof(Form));
    public static readonly StyledProperty<string?> CodeProperty = AvaloniaProperty.Register<LibraryEntryIcon, string?>(nameof(Code));

    public LibraryEntryIcon() { InitializeComponent(); Show(); }

    public SectionEditorType? Form { get => GetValue(FormProperty); set => SetValue(FormProperty, value); }
    public string? Code { get => GetValue(CodeProperty); set => SetValue(CodeProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FormProperty || change.Property == CodeProperty) Show();
    }

    private void Show()
    {
        if (FormIcon is null) return;
        FormIcon.IsVisible = Form is not null;
        if (Form is { } form) FormIcon.Type = form;
        CodeBox.IsVisible = Code is not null;
        CodeText.Text = Code;
    }
}
