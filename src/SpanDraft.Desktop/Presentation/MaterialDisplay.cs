using SpanDraft.Core.Materials;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.Presentation;

internal static class MaterialDisplay
{
    internal static string CategoryCode(MaterialCategory category) => category switch
    {
        MaterialCategory.StructuralSteel => Strings.StructuralSteelShort,
        MaterialCategory.StainlessSteel => Strings.StainlessSteelShort,
        MaterialCategory.AlloySteel => Strings.AlloySteelShort,
        MaterialCategory.Aluminium => Strings.AluminiumShort,
        MaterialCategory.Other => Strings.OtherShort,
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    internal static string Format(Material material)
    {
        ArgumentNullException.ThrowIfNull(material);
        string name = material.MaterialNumber is { } number ? $"{material.Name} ({number})" : material.Name;
        return material.OtherStandards.Count == 0 ? name : name + " · " + string.Join(" · ", material.OtherStandards);
    }
}
