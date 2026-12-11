namespace SpanDraft.Desktop.State;

/// <summary>Persistent identity and activation; magnitude and range come from the current beam.</summary>
public sealed record EditorSelfWeight(Guid Id, bool Enabled)
{
    public const string Symbol = "g";

    /// <summary>
    /// The name of a segment's self-weight: "g" for a beam of one segment, otherwise "g1", "g2", … in segment order.
    /// </summary>
    public static string SegmentName(int index, int count) =>
        count == 1 ? Symbol : Symbol + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Whether a name belongs to the self-weight: "g" in any case, or "g" with a number. The numbered form is
    /// case-sensitive, so the hinges' "G1", "G2", … stay free.
    /// </summary>
    public static bool IsSelfWeightName(string name) =>
        StringComparer.OrdinalIgnoreCase.Equals(name, Symbol)
        || name.Length > 1 && name[0] == 'g' && name.Skip(1).All(char.IsAsciiDigit);
    private Guid _id = Check(Id);

    /// <summary>The entity identity; an empty one is rejected by the constructor and by <c>with</c> alike.</summary>
    public Guid Id { get => _id; init => _id = Check(value); }

    private static Guid Check(Guid id) => id != Guid.Empty ? id : throw new ArgumentException("An entity ID is required.", nameof(Id));
}
