using System.Globalization;
using SpanDraft.Core.Units;

namespace SpanDraft.Desktop.Presentation;

/// <summary>Editable model values, independent of result rounding.</summary>
public static class InputQuantityFormatter
{
    /// <summary>
    /// The full value in the display unit as editable text: always decimal, never with an exponent or grouping.
    /// <see cref="TryParse"/> returns exactly <paramref name="siValue"/> for it.
    /// </summary>
    public static string FormatExact(double siValue, UnitDefinition unit, CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(unit);
        culture ??= CultureInfo.CurrentCulture;
        try
        {
            // The shortest round-trip digits of the display value, when they also lead back to the SI value.
            string text = QuantityFormatter.Plain(DecimalNumber.Parse(
                unit.FromSi(siValue).ToString("R", CultureInfo.InvariantCulture)), culture);
            if (RoundTrips(text)) return text;
        }
        catch (OverflowException) { /* Format a finite SI value beyond double's display-unit range. */ }
        // Otherwise the fewest exact significant digits that lead back to the SI value.
        var value = PresentationNumber.FromDouble(siValue) / unit.Scale;
        if (value.IsZero) return "0";
        string candidate = "";
        for (int digits = 1; digits <= MaximumExactDigits; digits++)
        {
            int exponent = value.DecimalExponent - digits + 1;
            candidate = QuantityFormatter.Plain(new((value / PresentationNumber.PowerOfTen(exponent)).RoundToInteger(), exponent), culture);
            if (RoundTrips(candidate)) break;
        }
        return candidate;

        bool RoundTrips(string text) => TryParse(text, unit, out double parsed, culture) && parsed == siValue;
    }

    // Enough digits to identify any double after an exact unit conversion; text stays below the parse limit.
    private const int MaximumExactDigits = 40;

    /// <summary>Shortest decimal degrees that parse to the same binary64 radian value.</summary>
    internal static string FormatAngle(double radians, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (radians == 0) return "0";
        var value = PresentationNumber.FromBinary64(radians) / UnitCatalog.Degree.Scale;
        for (int digits = 1; digits <= MaximumExactDigits; digits++)
        {
            int exponent = value.DecimalExponent - digits + 1;
            var scaled = value / PresentationNumber.PowerOfTen(exponent);
            var nearest = scaled.RoundToInteger();
            // Check neighbours too: the parser's binary64 rounding interval can be asymmetric.
            foreach (var integer in new[] { nearest, nearest - 1, nearest + 1 }
                .OrderBy(n => System.Numerics.BigInteger.Abs(n * scaled.Denominator - scaled.Numerator)).ThenBy(n => n))
            {
                string text = QuantityFormatter.Plain(new(integer, exponent), culture);
                if (TryParse(text, UnitCatalog.Degree, out double parsed, culture) && parsed == radians) return text;
            }
        }
        return FormatExact(radians, UnitCatalog.Degree, culture);
    }

    public static bool TryParse(string? text, UnitDefinition unit, out double siValue, CultureInfo? culture = null)
    {
        siValue = default;
        culture ??= CultureInfo.CurrentCulture;
        if (text is null || text.Length > 512) return false;
        var number = culture.NumberFormat;
        text = text.Trim(' ', '\t', '\r', '\n', '\v', '\f');
        if (text.Length > 0 && text[0] is '-' or QuantityFormatter.MinusSign
            && !text.StartsWith(number.NegativeSign, StringComparison.Ordinal))
            text = number.NegativeSign + text[1..];
        string normalized = text.Replace(number.NumberDecimalSeparator, ".")
            .Replace(number.NegativeSign, "-").Replace(number.PositiveSign, "+");
        ReadOnlySpan<char> groupSeparators = [' ', '\u00a0', '\u202f'];
        int firstGroupSeparator = normalized.AsSpan().IndexOfAny(groupSeparators);
        if (firstGroupSeparator >= 0)
        {
            // Every integer triplet must use the same separator.
            char groupSeparator = normalized[firstGroupSeparator];
            int integerEnd = normalized.IndexOfAny(['.', 'E', 'e']);
            string integer = integerEnd < 0 ? normalized : normalized[..integerEnd];
            if (integer.StartsWith('-') || integer.StartsWith('+')) integer = integer[1..];
            string[] groups = integer.Split(groupSeparator);
            if (groups.Length < 2 || groups[0].Length is < 1 or > 3
                || groups.Skip(1).Any(group => group.Length != 3)
                || groups.Any(group => group.Any(c => !char.IsAsciiDigit(c)))
                || integerEnd >= 0 && normalized.AsSpan(integerEnd).ContainsAny(groupSeparators)) return false;
            string separatorText = groupSeparator.ToString();
            text = text.Replace(separatorText, "");
            normalized = normalized.Replace(separatorText, "");
        }
        if (!double.TryParse(text, NumberStyles.Float, culture, out _)) return false;
        int separator = normalized.IndexOfAny(['E', 'e']);
        if (separator >= 0 && (!int.TryParse(normalized.AsSpan(separator + 1), CultureInfo.InvariantCulture, out int exponent)
            || exponent is < -400 or > 400)) return false;
        try
        {
            var value = PresentationNumber.Parse(normalized) * unit.Scale;
            siValue = value.ToDouble();
            return double.IsFinite(siValue) && (siValue != 0 || value.IsZero);
        }
        catch (Exception e) when (e is OverflowException or FormatException or ArgumentException) { return false; }
    }

    public static bool TryParseLength(string? text, UnitDefinition unit, out Length length)
    {
        length = default;
        if (!TryParse(text, unit, out double meters) || meters <= 0) return false;
        length = Length.FromMeters(meters);
        return true;
    }

    public static bool TryParsePosition(string? text, UnitDefinition unit, Length beamLength, out Length position)
    {
        position = default;
        // Inclusive endpoints retain the document's exact SI representation.
        if (text == FormatExact(beamLength.Meters, unit)) { position = beamLength; return true; }
        if (!TryParse(text, unit, out double meters) || meters < 0 || meters > beamLength.Meters) return false;
        position = Length.FromMeters(meters);
        return true;
    }
}
