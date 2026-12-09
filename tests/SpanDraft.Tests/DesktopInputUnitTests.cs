using System.Globalization;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

public sealed class DesktopInputUnitTests
{
    [Theory]
    [InlineData("de-DE", "30", "30")]
    [InlineData("en-US", "30", "30")]
    [InlineData("de-DE", "-30", "−30")]
    [InlineData("en-US", "-30", "−30")]
    [InlineData("de-DE", "12,345", "12,345")]
    [InlineData("en-US", "12.345", "12.345")]
    [InlineData("de-DE", "180", "180")]
    [InlineData("en-US", "-180", "−180")]
    public void AngleFormattingUsesShortRoundTripDegrees(string culture, string input, string expected)
    {
        var region = CultureInfo.GetCultureInfo(culture);
        Assert.True(InputQuantityFormatter.TryParse(input, UnitCatalog.Degree, out var radians, region));
        string text = InputQuantityFormatter.FormatAngle(radians, region);
        Assert.Equal(expected, text);
        Assert.True(InputQuantityFormatter.TryParse(text, UnitCatalog.Degree, out var parsed, region));
        Assert.Equal(radians, parsed);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void AngleFormattingPreservesSmallAndAdjacentValues(string culture)
    {
        var region = CultureInfo.GetCultureInfo(culture);
        foreach (double radians in new[] { double.Epsilon, -double.Epsilon, 1e-200, -1e-200,
            Math.BitDecrement(Math.PI / 6), Math.PI / 6, Math.BitIncrement(Math.PI / 6), Math.PI, -Math.PI })
        {
            string text = InputQuantityFormatter.FormatAngle(radians, region);
            Assert.NotEqual("0", text);
            Assert.True(InputQuantityFormatter.TryParse(text, UnitCatalog.Degree, out var parsed, region), text);
            Assert.Equal(radians, parsed);
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void WholeDegreeInputsRemainWholeAcrossTheSliderRange(string culture)
    {
        var region = CultureInfo.GetCultureInfo(culture);
        for (int degrees = -180; degrees <= 180; degrees++)
        {
            string input = degrees.ToString(region);
            Assert.True(InputQuantityFormatter.TryParse(input, UnitCatalog.Degree, out var radians, region));
            string text = InputQuantityFormatter.FormatAngle(radians, region);
            Assert.Equal(input.Replace('-', '−'), text);
            Assert.True(InputQuantityFormatter.TryParse(text, UnitCatalog.Degree, out var parsed, region));
            Assert.Equal(radians, parsed);
        }
    }

    public static IEnumerable<object[]> UnitCases()
    {
        foreach (string culture in new[] { "de-DE", "en-US" })
        foreach (var quantity in new[] { QuantityKind.BeamLength, QuantityKind.TransverseForce, QuantityKind.Moment, QuantityKind.DistributedLoad })
        foreach (var unit in UnitCatalog.All.Where(u => u.Dimension == UnitCatalog.DimensionOf(quantity)))
            yield return [culture, quantity, unit.Id];
    }

    [Theory]
    [MemberData(nameof(UnitCases))]
    public void EditableFormattingParsingAndInvalidValuesUseTheSelectedUnits(string culture, QuantityKind quantity, string unitId)
    {
        using var scope = new ResultCultureScope(culture, culture == "de-DE" ? "en-US" : "de-DE");
        var unit = UnitCatalog.All.Single(u => u.Id == unitId);
        Assert.Equal(UnitCatalog.DimensionOf(quantity), unit.Dimension);
        foreach (double original in new[] { 0d, .027387593197926163, -1234.5678901234567, 1e-200, 1e200 })
        {
            // The editing text is decimal without exponent or grouping and leads back to exactly the SI value.
            string text = InputQuantityFormatter.FormatExact(original, unit);
            Assert.DoesNotContain("E", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\u202f", text);
            Assert.True(InputQuantityFormatter.TryParse(text, unit, out double parsed), $"{unit.Id}: {original:R} -> {text}");
            Assert.Equal(original, parsed);
        }
        string changed = culture == "de-DE" ? "-1,25" : "-1.25";
        Assert.True(InputQuantityFormatter.TryParse(changed, unit, out double value));
        Assert.Equal(unit.ToSi(-1.25), value);
        foreach (string invalid in new[] { "", "-", "no", "NaN", "Infinity", "∞", "1e999", "1e-999", "1,234,567", "1.234.567" })
            Assert.False(InputQuantityFormatter.TryParse(invalid, unit, out _), invalid);
        Assert.False(InputQuantityFormatter.TryParse(culture == "de-DE" ? "1.25" : "1,25", unit, out _));
    }

    [Theory]
    [InlineData("de-DE", "1\u202f234,5")]
    [InlineData("en-US", "1\u202f234.5")]
    public void DisplayedIntegerGroupsParseBackThroughTheRegionalInputPipeline(string culture, string expected)
    {
        using var scope = new ResultCultureScope(culture, culture == "de-DE" ? "en-US" : "de-DE");
        var options = new ResultPresentationOptions(significantDigits: 5, notation: EngineeringNotation.Off);
        foreach (double sign in new[] { 1d, -1d })
        {
            double original = sign * 1.2345;
            string displayed = QuantityFormatter.FormatResultNumber(original, QuantityKind.BeamLength, options);
            Assert.Equal((sign < 0 ? "−" : "") + expected, displayed);
            Assert.True(InputQuantityFormatter.TryParse(displayed, UnitCatalog.Millimeter, out var parsed));
            Assert.Equal(original, parsed);
        }
        Assert.True(InputQuantityFormatter.TryParse("+" + expected, UnitCatalog.Millimeter, out var positive));
        Assert.Equal(1.2345, positive);
        Assert.True(InputQuantityFormatter.TryParse(expected + "e-2", UnitCatalog.Newton, out var exponent));
        Assert.Equal(12.345, exponent);
        string otherRegion = culture == "de-DE" ? "1\u202f234.5" : "1\u202f234,5";
        Assert.False(InputQuantityFormatter.TryParse(otherRegion, UnitCatalog.Millimeter, out _));
        Assert.True(InputQuantityFormatter.TryParse(otherRegion, UnitCatalog.Millimeter, out var overridden,
            CultureInfo.GetCultureInfo(culture == "de-DE" ? "en-US" : "de-DE")));
        Assert.Equal(1.2345, overridden);
    }

    [Theory]
    [InlineData("de-DE", ',')]
    [InlineData("en-US", '.')]
    public void IntegerGroupsAcceptEachSupportedSpaceAndBothMinusSigns(string culture, char decimalSeparator)
    {
        var region = CultureInfo.GetCultureInfo(culture);
        foreach (char group in new[] { ' ', '\u00a0', '\u202f' })
        {
            string integer = $"400{group}000";
            Assert.True(InputQuantityFormatter.TryParse(integer, UnitCatalog.Newton, out double parsed, region), integer);
            Assert.Equal(400000, parsed);
            foreach (char minus in new[] { '-', '−' })
            {
                string text = $"{minus}1{group}234{group}567{decimalSeparator}5";
                Assert.True(InputQuantityFormatter.TryParse(text, UnitCatalog.Newton, out parsed, region), text);
                Assert.Equal(-1234567.5, parsed);
            }
        }
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void GroupRemovalPreservesAllEditableDigitsAndMultipleIntegerTriplets(string culture)
    {
        using var scope = new ResultCultureScope(culture, culture);
        const double original = 12200.050001234567;
        string editable = InputQuantityFormatter.FormatExact(original, UnitCatalog.Newton);
        string grouped = editable.Insert(2, QuantityFormatter.GroupSeparator);
        Assert.True(InputQuantityFormatter.TryParse(grouped, UnitCatalog.Newton, out var parsed));
        Assert.Equal(original, parsed);
        // Whole units are never rounded away, so integers keep every digit and all triplets.
        var options = new ResultPresentationOptions(significantDigits: 5, notation: EngineeringNotation.Off);
        foreach (double value in new[] { 1234567890d, -1234567890d })
        {
            string display = QuantityFormatter.FormatResultNumber(value, QuantityKind.TransverseForce, options);
            Assert.Equal(3, display.Count(c => c == '\u202f'));
            Assert.True(InputQuantityFormatter.TryParse(display, UnitCatalog.Newton, out parsed));
            Assert.Equal(value, parsed);
        }
    }

    [Theory]
    [InlineData("de-DE", ',')] [InlineData("en-US", '.')]
    public void MalformedGroupsAndUnrelatedSeparatorsRemainInvalid(string culture, char decimalSeparator)
    {
        using var scope = new ResultCultureScope(culture, culture);
        foreach (string invalid in new[]
        {
            "\u202f123", "123\u202f", "\u00a0123", "123\u00a0", "1\t234", "1\u2009234",
            "1.234\u202f567", "1,234\u202f567", "12.200,05", "12,200.05",
            "12\u202f200 000", "12\u00a0200\u202f000", "12 200\u00a0000"
        }) Assert.False(InputQuantityFormatter.TryParse(invalid, UnitCatalog.Newton, out _), invalid);
        foreach (char group in new[] { ' ', '\u00a0', '\u202f' })
        foreach (string invalid in new[]
        {
            $"40{group}00", $"400{group}00", $"1{group}23{group}456", $"1234{group}567",
            $"12{group}3456", $"12{group}{group}345", $"12{group}+200", $"−{group}123",
            $"1{group}234{decimalSeparator}{group}5", $"1{group}234e{group}3", $"12{group}200e1{group}000"
        }) Assert.False(InputQuantityFormatter.TryParse(invalid, UnitCatalog.Newton, out _), invalid);
    }

    public static IEnumerable<object[]> DraftCases()
    {
        foreach (string culture in new[] { "de-DE", "en-US" })
        foreach (int index in Enumerable.Range(0, 5)) yield return [culture, index];
    }

    private static EditorDocument Document() => new(Length.FromMeters(1), ProjectTemplates.Material, ProjectTemplates.Section);
    private static UnitProfile Profile(int index) => index == 4
        ? UnitProfile.Default.WithUnit(QuantityKind.BeamLength, UnitCatalog.Inch) : PresentationTestProfiles.Profile(index);

    [Theory]
    [MemberData(nameof(DraftCases))]
    public void AllDraftFieldsDisplayConvertAndPreserveUnchangedSiValues(string culture, int index)
    {
        using var scope = new ResultCultureScope(culture, culture == "de-DE" ? "en-US" : "de-DE");
        var profile = Profile(index);
        var document = Document();
        var original = Length.FromMeters(.027387593197926163);
        double raw = -1234.5678901234567;
        var positionUnit = profile[QuantityKind.BeamLength];
        var support = new SupportDraftViewModel(() => document, null, SupportType.Pinned, original, profile);
        Assert.Equal(positionUnit.Symbol, support.PositionUnit);
        Assert.Equal(InputQuantityFormatter.FormatExact(original.Meters, positionUnit), support.PositionText);
        Assert.True(support.TryGetValue(out var position)); Assert.Equal(original, position);
        var changedPosition = Length.FromMeters(.5);
        support.PositionText = InputQuantityFormatter.FormatExact(changedPosition.Meters, positionUnit);
        Assert.True(support.TryGetValue(out position)); Assert.Equal(.5, position.Meters, 14);
        support.PositionText = "-1"; Assert.False(support.IsValid);

        foreach (var kind in Enum.GetValues<PointLoadKind>())
        {
            var unit = profile[kind == PointLoadKind.Force ? QuantityKind.TransverseForce : QuantityKind.Moment];
            var point = new PointLoadDraftViewModel(() => document, null, kind, original, raw, profile);
            Assert.Equal(unit.Symbol, point.Unit); Assert.Equal(positionUnit.Symbol, point.PositionUnit);
            Assert.Equal(InputQuantityFormatter.FormatExact(raw, unit), point.ValueText);
            Assert.True(point.TryGetValues(out position, out double value));
            Assert.Equal(original, position); Assert.Equal(raw, value);
            point.PositionText = InputQuantityFormatter.FormatExact(.5, positionUnit);
            point.ValueText = InputQuantityFormatter.FormatExact(-500, unit);
            Assert.True(point.TryGetValues(out position, out value));
            Assert.Equal(.5, position.Meters, 14); Assert.Equal(-500, value, 10);
            point.ValueText = "NaN"; Assert.False(point.IsValid);
            point.ValueText = InputQuantityFormatter.FormatExact(raw, unit);
            point.PositionText = InputQuantityFormatter.FormatExact(original.Meters, positionUnit);
            Assert.True(point.TryGetValues(out position, out value));
            Assert.Equal(original, position); Assert.Equal(raw, value);
        }

        var end = Length.FromMeters(.9876543210987654);
        var intensityUnit = profile[QuantityKind.DistributedLoad];
        var distributed = new DistributedLoadDraftViewModel(() => document, null, original, end, raw, profile);
        Assert.Equal(positionUnit.Symbol, distributed.PositionUnit); Assert.Equal(intensityUnit.Symbol, distributed.IntensityUnit);
        Assert.True(distributed.TryGetValues(out var start, out var stop, out double intensity, out double endIntensity));
        Assert.Equal(original, start); Assert.Equal(end, stop); Assert.Equal(raw, intensity); Assert.Equal(raw, endIntensity);
        distributed.StartText = InputQuantityFormatter.FormatExact(.2, positionUnit);
        distributed.EndText = InputQuantityFormatter.FormatExact(.8, positionUnit);
        distributed.StartIntensityText = InputQuantityFormatter.FormatExact(-500, intensityUnit);
        Assert.True(distributed.TryGetValues(out start, out stop, out intensity, out endIntensity));
        Assert.Equal(.2, start.Meters, 14); Assert.Equal(.8, stop.Meters, 14); Assert.Equal(-500, intensity, 10);
        Assert.Equal(-500, endIntensity, 10); // The untouched end intensity follows the start intensity.
        distributed.EndText = distributed.StartText; Assert.False(distributed.IsValid);
        distributed.EndText = "bad"; Assert.False(distributed.IsValid);
    }

    [Theory]
    [MemberData(nameof(DraftCases))]
    public void LengthAndFocusPreserveTheExactOriginalAndConvertOnlyChangedText(string culture, int index)
    {
        using var scope = new ResultCultureScope(culture, culture == "de-DE" ? "en-US" : "de-DE");
        var profile = Profile(index);
        var unit = profile[QuantityKind.BeamLength];
        Length current = Length.FromMeters(1.0000000000000002), original = current;
        bool preserve = false;
        var input = new LengthInputViewModel(() => current, value => { current = value; return LengthCommitResult.Success; },
            () => preserve, () => unit);
        input.Begin(); Assert.Equal(InputQuantityFormatter.FormatExact(original.Meters, unit), input.Text);
        Assert.Equal(unit.Symbol, input.Unit); Assert.True(input.Confirm()); Assert.Equal(original, current);
        input.Begin(); input.Text = InputQuantityFormatter.FormatExact(2.5, unit);
        preserve = true; input.LoseFocus(); Assert.True(input.IsEditing); Assert.Equal(original, current);
        preserve = false; input.LoseFocus(); Assert.False(input.IsEditing); Assert.Equal(2.5, current.Meters, 14);
        input.Begin(); input.Text = "-1"; Assert.False(input.Confirm()); Assert.True(input.HasError);
        input.LoseFocus(); Assert.False(input.IsEditing); Assert.False(input.HasError);
        Assert.Equal(2.5, current.Meters, 14);
    }

    [Theory]
    [InlineData("mm")]
    [InlineData("m")]
    [InlineData("ft")]
    [InlineData("in")]
    public void PositionEndpointsAreInclusiveAndRetainTheExactBeamLength(string id)
    {
        var unit = UnitCatalog.All.Single(u => u.Id == id);
        var length = Length.FromMeters(1.0000000000000002);
        Assert.True(InputQuantityFormatter.TryParsePosition(InputQuantityFormatter.FormatExact(length.Meters, unit), unit, length, out var endpoint));
        Assert.Equal(length, endpoint);
        Assert.True(InputQuantityFormatter.TryParsePosition("0", unit, length, out var zero));
        Assert.Equal(0, zero.Meters);
        Assert.False(InputQuantityFormatter.TryParsePosition(InputQuantityFormatter.FormatExact(2, unit), unit, length, out _));
        Assert.False(InputQuantityFormatter.TryParseLength("0", unit, out _));
        Assert.False(InputQuantityFormatter.TryParseLength("-1", unit, out _));
    }

    [Fact]
    public void ExtendedDisplayRangeAndConversionUnderflowDoNotLoseSiValues()
    {
        foreach (var unit in new[] { UnitCatalog.Millimeter, UnitCatalog.KipPerFoot, UnitCatalog.Megapascal })
        foreach (double value in new[] { double.MaxValue, double.Epsilon, -double.MaxValue, -double.Epsilon })
        {
            string text = InputQuantityFormatter.FormatExact(value, unit);
            Assert.True(InputQuantityFormatter.TryParse(text, unit, out double parsed), $"{unit.Id}: {value:R} -> {text}");
            Assert.Equal(value, parsed);
        }
        Assert.False(InputQuantityFormatter.TryParse("1E-324", UnitCatalog.Millimeter, out _));
        Assert.False(InputQuantityFormatter.TryParse("1E308", UnitCatalog.Kip, out _));
        Assert.True(InputQuantityFormatter.TryParseLength("1E309", UnitCatalog.Millimeter, out var length));
        Assert.Equal(1e306, length.Meters);
        Assert.False(InputQuantityFormatter.TryParseLength("1E312", UnitCatalog.Millimeter, out _));
    }
}
