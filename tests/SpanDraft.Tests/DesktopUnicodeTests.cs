using SpanDraft.Desktop.Resources;
using Xunit;

namespace SpanDraft.Tests;

public sealed class DesktopUnicodeTests
{
    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    [InlineData("fr-FR")]
    public void CompiledResourcesRetainGermanUnicodeAndEnglishFallback(string culture)
    {
        using var scope = new UiCultureScope(culture);
        string[] expected = culture == "de-DE"
            ? ["Ändern", "Übernehmen", "Öffnen…", "Rückgängig", "Löschen", "Balkenlänge", "Projekt schließen", "Balkenmodell", "Länge {0} {1}"]
            : ["Change", "Apply", "Open…", "Undo", "Delete", "Beam Length", "Close Project", "Beam model", "Length {0} {1}"];
        Assert.Equal(expected, new[] { Strings.Change, Strings.Apply, Strings.Open, Strings.Undo, Strings.Delete,
            Strings.BeamLength, Strings.CloseProject, Strings.BeamModel, Strings.OverviewLength });
    }
}
