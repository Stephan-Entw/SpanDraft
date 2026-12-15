namespace SpanDraft.Desktop.Libraries;

/// <summary>
/// Names that own groups must never take: the shape groups, favorites, project snapshots and the planned custom group in
/// German and English. The list is fixed and independent of the active UI language, so a library file means the same on
/// every machine. Former labels of the manual shape stay reserved.
/// </summary>
public static class SectionLibraryGroupNames
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        // Shape groups.
        "Rechteck", "Rectangle", "Rechteckrohr", "Rectangular hollow section", "Kreis", "Circle", "Rundrohr", "Circular hollow section",
        "I/H-Profil", "I/H section", "U-Profil", "U section", "T-Profil", "T section", "Winkelprofil", "Angle",
        "Manuell A/I/W", "Manual A/I/W", "Manuell", "Manual", "Benutzerdefiniert (A/I/W)", "Custom (A/I/W)",
        // Favorites, project snapshots and the custom group.
        "Favoriten", "Favorites", "Projektsnapshots", "Project snapshots", "Im Projekt", "In project",
        "Benutzerdefiniert", "Custom"
    };

    public static bool IsReserved(string name) => Reserved.Contains(name);

    internal static IReadOnlyCollection<string> All => Reserved;
}
