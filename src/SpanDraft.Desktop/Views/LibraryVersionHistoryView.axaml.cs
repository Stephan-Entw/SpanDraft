using Avalonia.Controls;

namespace SpanDraft.Desktop.Views;

/// <summary>The content of the version history dialog: the kept states of a library, newest first.</summary>
public partial class LibraryVersionHistoryView : UserControl
{
    public LibraryVersionHistoryView()
    {
        InitializeComponent();
        Controls.DialogList.ConfirmWithEnter(HistoryList);
    }
}
