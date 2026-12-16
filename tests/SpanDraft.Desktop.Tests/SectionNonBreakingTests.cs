using SpanDraft.Desktop.Resources;
using Xunit;

namespace SpanDraft.Tests;

public sealed class SectionNonBreakingTests
{
    private const string N = " ";

    [Theory]
    [InlineData("I/H-Profil 100 × 100 × 12 × 10 mm (r = 5 mm)", $"I/H-Profil 100 × 100 × 12 × 10{N}mm (r{N}={N}5{N}mm)")]
    [InlineData("Kreis Ø50 mm", $"Kreis Ø50{N}mm")]
    [InlineData("Rechteck 70 × 100 mm", $"Rechteck 70 × 100{N}mm")]
    [InlineData("S235 Profil", "S235 Profil")] // a word after a number is not a unit
    [InlineData("Welle 12", "Welle 12")]
    public void NumberUnitAndRadiusSuffixStayTogetherAndNothingElseChanges(string name, string expected)
    {
        Assert.Equal(expected, SectionDisplay.NonBreaking(name));
        Assert.Equal(name, SectionDisplay.NonBreaking(name).Replace(N, " "));
    }
}
