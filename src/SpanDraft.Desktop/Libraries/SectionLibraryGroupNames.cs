namespace SpanDraft.Desktop.Libraries;

/// <summary>
/// Names that the user cannot enter for a new or renamed own group: the shape groups, favorites, project snapshots and
/// the planned custom group in German and English, and former labels of the manual shape. The list is independent of
/// the active UI language and may grow with new shapes, labels or languages. It is an input rule only: reading never
/// depends on it, so a stored group keeps its name when the list grows. Whether a stored name is shown next to an equal
/// standard label is decided by the display, not by this list.
/// </summary>
public static class SectionLibraryGroupNames
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        // Shape groups.
        "Rechteck", "Rectangle", "Rechteckrohr", "Rectangular hollow section", "Kreis", "Circle", "Rundrohr", "Circular hollow section",
        "I/H-Profil", "I/H section", "U-Profil", "U section", "T-Profil", "T section", "Winkelprofil", "Angle",
        "Konturprofil", "Konturprofile", "Contour profile", "Contour profiles",
        "Manuell A/I/W", "Manual A/I/W", "Manuell", "Manual", "Benutzerdefiniert (A/I/W)", "Custom (A/I/W)",
        // Favorites, project snapshots and the custom group.
        "Favoriten", "Favorites", "Projektsnapshots", "Project snapshots", "Im Projekt", "In project",
        "Benutzerdefiniert", "Custom"
    };

    public static bool IsReserved(string name) => Reserved.Contains(name);

    /// <summary>The input rule for a name the user enters for a new or renamed own group.</summary>
    /// <exception cref="ArgumentException">The name is invalid or reserved.</exception>
    public static void ValidateEntered(string name)
    {
        LibraryNames.Validate(name);
        if (IsReserved(name)) throw new ArgumentException("The group name is reserved.", nameof(name));
    }

    internal static IReadOnlyCollection<string> All => Reserved;
}
