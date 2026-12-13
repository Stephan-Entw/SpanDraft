using Avalonia.Controls;

namespace SpanDraft.Desktop.Controls;

/// <summary>One column contract for the fixed table heading and every native selection row.</summary>
public sealed class MaterialTableColumns : Grid
{
    public MaterialTableColumns()
    {
        ColumnDefinitions = new("50*,18*,12*,20*");
        ColumnDefinitions[0].MinWidth = 200;
        ColumnDefinitions[1].MinWidth = 120;
        ColumnDefinitions[2].MinWidth = 80;
        ColumnDefinitions[3].MinWidth = 120;
        ColumnSpacing = 8;
    }
}
