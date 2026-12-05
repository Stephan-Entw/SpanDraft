using System.Buffers.Binary;
using System.Buffers.Text;
using System.Text;
using System.Globalization;
using ACadSharp;
using ACadSharp.Exceptions;

namespace SpanDraft.Import.Reader;

// Records source evidence only where the object model drops it or cannot prove completeness.
internal sealed partial class DxfSource
{
    internal static ReadOnlySpan<byte> BinarySignature => "AutoCAD Binary DXF\r\n\u001a\0"u8;

    public RawField<string> Version { get; private set; }
    public Dictionary<string, RawField<int>> Header { get; } = new(StringComparer.Ordinal);
    public List<DxfRecord> Graphics { get; } = [];
    public List<DxfRecord> Blocks { get; } = [];
    public Dictionary<ulong, DxfRecord> Objects { get; } = [];
    public Dictionary<ulong, string> BlockRecordNames { get; } = [];
    public Dictionary<ulong, int> HandleCounts { get; } = [];
    public bool Legacy { get; private set; }
    // R13 and later. A drawing without a version is read like a pre-R13 one; conflicting versions waive nothing.
    public bool RequiresSubclassMarkers => Version.Presence == RawPresence.Unavailable ||
        Version is { HasValue: true, Value: { } version } && string.CompareOrdinal(version, "AC1012") >= 0;
    public bool HasOrphanSplineComponent { get; private set; }
    public RawField<double> LineTypeScale { get; private set; }

    public static DxfSource Inspect(byte[] bytes, bool binary, CadReadBudget budget, CancellationToken token)
    {
        var result = new DxfSource();
        var cursor = new PairCursor(bytes, binary);
        string? section = null;
        string? variable = null;
        DxfRecord? block = null, record = null, sequence = null;
        bool sectionNameExpected = false, drawingSection = false;
        int comments = 0, pairs = 0, controls = 0;
        bool extensionDictionary = false, modernEncoding = false;
        while (cursor.Next())
        {
            if ((pairs++ & 255) == 0)
                token.ThrowIfCancellationRequested();

            if (cursor.Code == 999)
            {
                if (++comments > 128)
                    throw new CadLimitException("DXF comment nesting limit exceeded.");
                continue;
            }

            comments = 0;
            if (sectionNameExpected)
            {
                if (cursor.Code != 2)
                    throw new InvalidDataException("A DXF SECTION lacks its group 2 name.");
                section = cursor.Text();
                drawingSection |= section is "BLOCKS" or "ENTITIES";
                sectionNameExpected = false;
                continue;
            }

            if (cursor.Code == 0)
            {
                if (controls != 0 && extensionDictionary)
                    record?.MarkExtensionDictionaryUnavailable();
                result.Finish(record);
                string type = cursor.Text();
                if (section is null)
                {
                    if (type == "EOF" && drawingSection)
                        return result;
                    if (type != "SECTION")
                        throw new InvalidDataException("Expected a DXF SECTION or EOF after drawing data.");
                    sectionNameExpected = true;
                }
                else if (type == "ENDSEC")
                {
                    section = null;
                    block = sequence = null;
                }
                else if (section is "ENTITIES" or "BLOCKS" or "TABLES" or "OBJECTS")
                {
                    budget.Charge(1, type.Length * sizeof(char));
                    record = new DxfRecord(type, cursor.Position, section, block);
                    if (type == "BLOCK" && section == "BLOCKS")
                    {
                        block = record;
                        result.Blocks.Add(record);
                    }
                    else if (type == "ENDBLK")
                    {
                        block = sequence = null;
                    }
                    else if (section is "BLOCKS" or "ENTITIES")
                    {
                        if (type is "VERTEX" or "ATTRIB" && sequence is not null &&
                            (type == "VERTEX" ? sequence.Type == "POLYLINE" : sequence.Type == "INSERT"))
                        {
                            sequence.AddChild(record);
                        }
                        else if (type != "SEQEND")
                        {
                            result.Graphics.Add(record);
                            sequence = type is "POLYLINE" or "INSERT" ? record : null;
                        }
                        else
                        {
                            if (sequence is not null)
                                sequence.SequenceEnd = record;
                            sequence = null;
                        }
                    }

                    controls = 0;
                    extensionDictionary = false;
                    continue;
                }

                record = null;
                variable = null;
                continue;
            }

            if (section == "HEADER")
            {
                if (IsReferenceGroup(cursor.Code) && cursor.TryHandle(out ulong headerTarget) && headerTarget != 0)
                {
                    if (result.headerReferences.Add(headerTarget))
                        budget.Charge(1, sizeof(ulong));
                }
                if (cursor.Code == 9)
                    variable = cursor.Text();
                else if (variable == "$ACADVER" && cursor.Code == 1)
                {
                    result.Version = result.Version.Presence == RawPresence.Missing
                        ? RawField<string>.Stored(cursor.Text()) : RawField<string>.Unavailable;
                    if (result.Version is { HasValue: true, Value: { } version } &&
                        (!Enum.TryParse<ACadVersion>(version, out var parsedVersion) ||
                            !string.Equals(parsedVersion.ToString(), version, StringComparison.Ordinal) || parsedVersion < ACadVersion.AC1002))
                        throw new CadNotSupportedException();
                    result.Legacy = result.Version.Value == "AC1009";
                    modernEncoding = result.Version.Value is { } knownVersion &&
                        string.CompareOrdinal(knownVersion, "AC1021") >= 0;
                    if (modernEncoding)
                        cursor.TextEncoding = new UTF8Encoding(false, true);
                }
                else if (cursor.Code == 3 && variable == "$DWGCODEPAGE" && !modernEncoding)
                    cursor.TextEncoding = SourceEncoding(cursor.Text());
                else if (cursor.Code == 40 && variable == "$LTSCALE")
                    result.LineTypeScale = result.LineTypeScale.Presence == RawPresence.Missing && cursor.TryNumber(out double scale)
                        ? RawField<double>.Stored(scale) : RawField<double>.Unavailable;
                else if (cursor.Code == 70 && variable is "$INSUNITS" or "$MEASUREMENT" or "$LUNITS" or "$PSLTSCALE" or "$MSLTSCALE")
                {
                    result.Header[variable] = !result.Header.ContainsKey(variable) && cursor.TryNumber(out double value)
                        ? RawField<int>.Stored((int)value)
                        : RawField<int>.Unavailable;
                }
                continue;
            }

            if (record is null)
                continue;
            if (IsReferenceGroup(cursor.Code) && cursor.TryHandle(out ulong target) && target != 0)
                record.AddReference(cursor.Code, target, controls != 0, budget);
            if (cursor.Code == 102)
            {
                string control = cursor.Text();
                if (control.StartsWith('{'))
                {
                    if (controls == 0)
                    {
                        extensionDictionary = control == "{ACAD_XDICTIONARY";
                        if (extensionDictionary)
                            record.DeclareExtensionDictionary();
                    }
                    controls++;
                }
                else if (control == "}" && controls > 0)
                {
                    controls--;
                    if (controls == 0)
                        extensionDictionary = false;
                }
                continue;
            }
            if (controls == 1 && extensionDictionary && cursor.Code == 360)
                record.ReadExtensionDictionary(ref cursor);
            else if (controls == 0 && cursor.Code < 1000)
                record.Read(ref cursor, budget);
        }

        throw new EndOfStreamException("DXF ended without a drawing section followed by EOF.");
    }

    private static Encoding? SourceEncoding(string name)
    {
        name = name.ToLowerInvariant();
        int codePage = name switch
        {
            "ascii" => 20127,
            "big5" => 950,
            "gb2312" => 936,
            "kcs5601" => 949,
            "johab" => 1361,
            "utf8" or "utf-8" => 65001,
            _ => 0,
        };
        if (codePage == 0)
        {
            int prefix = name.StartsWith("ansi_", StringComparison.Ordinal) ? 5
                : name.StartsWith("ansi", StringComparison.Ordinal) ? 4
                : name.StartsWith("dos", StringComparison.Ordinal) ? 3 : 0;
            if (prefix == 0 || !int.TryParse(name.AsSpan(prefix), NumberStyles.None, CultureInfo.InvariantCulture, out codePage))
                return null;
        }
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(codePage,
                    EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
                ?? Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private void Finish(DxfRecord? record)
    {
        HasOrphanSplineComponent |= record?.RepeatedGeometry?.OrphanSplineComponent == true;
        if (record is not null)
            AddEvidence(record);
        if (record?.Handle is not { } handle || handle == 0)
            return;
        HandleCounts[handle] = HandleCounts.GetValueOrDefault(handle) + 1;
        if (record is { Type: "BLOCK_RECORD", Name: not null })
            BlockRecordNames.TryAdd(handle, record.Name);
        if (record.Section == "OBJECTS")
            Objects.TryAdd(handle, record);
    }

    internal ref struct PairCursor
    {
        private readonly ReadOnlySpan<byte> bytes;
        private readonly bool binary;
        private readonly bool legacyBinary;
        private ReadOnlySpan<byte> value;
        private int offset;
        private GroupCodeValueType kind;

        public PairCursor(ReadOnlySpan<byte> bytes, bool binary)
        {
            this.bytes = bytes;
            this.binary = binary;
            offset = binary ? BinarySignature.Length : bytes.StartsWith("\uFEFF"u8) ? 3 : 0;
            if (binary && bytes.Length - offset >= 2)
                legacyBinary = bytes[offset] == 255 || (bytes[offset] == 0 && bytes[offset + 1] != 0);
        }

        public Encoding? TextEncoding { get; set; } = new UTF8Encoding(false, true);
        public int Code { get; private set; }
        public int Position { get; private set; }

        public bool Next()
        {
            if (offset >= bytes.Length)
                return false;
            Position = offset;
            if (!binary)
            {
                var group = Trim(ReadLine());
                if (!Utf8Parser.TryParse(group, out int code, out int consumed) || consumed != group.Length)
                    throw new InvalidDataException($"Invalid DXF group at byte {Position}.");
                Code = code;
                kind = GroupCodeValue.TransformValue(code);
                if (offset == bytes.Length)
                    throw new EndOfStreamException("Missing DXF group value.");
                value = ReadLine();
                return true;
            }

            int lead = legacyBinary ? ReadBytes(1)[0] : 255;
            Code = lead == 255 ? BinaryPrimitives.ReadInt16LittleEndian(ReadBytes(2)) : lead;
            kind = GroupCodeValue.TransformValue(Code);
            value = kind switch
            {
                GroupCodeValueType.String or GroupCodeValueType.Comment or GroupCodeValueType.ExtendedDataString
                    or GroupCodeValueType.Handle or GroupCodeValueType.ObjectId or GroupCodeValueType.ExtendedDataHandle => ReadString(),
                GroupCodeValueType.Chunk or GroupCodeValueType.ExtendedDataChunk => ReadBytes(ReadBytes(1)[0]),
                GroupCodeValueType.Bool => ReadBytes(1),
                GroupCodeValueType.Byte or GroupCodeValueType.Int16 or GroupCodeValueType.ExtendedDataInt16 => ReadBytes(2),
                GroupCodeValueType.Int32 or GroupCodeValueType.ExtendedDataInt32 => ReadBytes(4),
                GroupCodeValueType.Int64 or GroupCodeValueType.Point3D or GroupCodeValueType.Double
                    or GroupCodeValueType.ExtendedDataDouble => ReadBytes(8),
                _ => throw new InvalidDataException($"Unknown binary DXF group {Code} at byte {Position}."),
            };
            return true;
        }

        public string Text() => Decode(Trim(value)) ?? string.Empty;

        public string? SourceText() => Decode(Trim(value));

        public string? ExactText() => Decode(value);

        private string? Decode(ReadOnlySpan<byte> text)
        {
            if (TextEncoding is null && text.IndexOfAnyInRange((byte)128, byte.MaxValue) >= 0)
                return null;
            try
            {
                return (TextEncoding ?? Encoding.ASCII).GetString(text);
            }
            catch (DecoderFallbackException)
            {
                return null;
            }
        }

        public bool TryHandle(out ulong handle)
        {
            var text = Trim(value);
            return Utf8Parser.TryParse(text, out handle, out int read, 'X') && read == text.Length;
        }

        public bool IsNumeric => kind is GroupCodeValueType.Double or GroupCodeValueType.Point3D or GroupCodeValueType.Int16
            or GroupCodeValueType.Int32 or GroupCodeValueType.Int64 or GroupCodeValueType.Byte or GroupCodeValueType.Bool;

        public bool TryNumber(out double number)
        {
            if (binary)
            {
                number = kind switch
                {
                    GroupCodeValueType.Double or GroupCodeValueType.Point3D => BinaryPrimitives.ReadDoubleLittleEndian(value),
                    GroupCodeValueType.Int64 => BinaryPrimitives.ReadInt64LittleEndian(value),
                    GroupCodeValueType.Int32 => BinaryPrimitives.ReadInt32LittleEndian(value),
                    GroupCodeValueType.Int16 or GroupCodeValueType.Byte => BinaryPrimitives.ReadInt16LittleEndian(value),
                    GroupCodeValueType.Bool => value[0],
                    _ => double.NaN,
                };
                return double.IsFinite(number);
            }
            var trimmed = Trim(value);
            if (kind is GroupCodeValueType.Double or GroupCodeValueType.Point3D)
                return Utf8Parser.TryParse(trimmed, out number, out int consumed) &&
                    consumed == trimmed.Length && double.IsFinite(number);
            bool parsed = Utf8Parser.TryParse(trimmed, out long i, out int read) && read == trimmed.Length;
            number = i;
            return parsed && (kind switch
            {
                GroupCodeValueType.Int64 => true,
                GroupCodeValueType.Int32 => i is >= int.MinValue and <= int.MaxValue,
                GroupCodeValueType.Int16 or GroupCodeValueType.Byte => i is >= short.MinValue and <= short.MaxValue,
                GroupCodeValueType.Bool => i is >= byte.MinValue and <= byte.MaxValue,
                _ => false,
            });
        }

        private ReadOnlySpan<byte> ReadLine()
        {
            int length = bytes[offset..].IndexOfAny((byte)'\n', (byte)'\r');
            if (length < 0)
                return ReadBytes(bytes.Length - offset);
            var line = ReadBytes(length);
            byte end = bytes[offset++];
            if (end == '\r' && offset < bytes.Length && bytes[offset] == '\n')
                offset++;
            return line;
        }

        private ReadOnlySpan<byte> ReadString()
        {
            int length = bytes[offset..].IndexOf((byte)0);
            if (length < 0)
                throw new EndOfStreamException("Unterminated binary DXF string.");
            var text = ReadBytes(length);
            offset++;
            return text;
        }

        private ReadOnlySpan<byte> ReadBytes(int count)
        {
            if (count > 1024 * 1024)
                throw new CadLimitException("DXF group size exceeds the source inspection limit.");
            if (count > bytes.Length - offset)
                throw new EndOfStreamException("Truncated binary DXF group.");
            var segment = bytes.Slice(offset, count);
            offset += count;
            return segment;
        }

        private static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> text)
        {
            while (!text.IsEmpty && text[0] is (byte)' ' or (byte)'\t')
                text = text[1..];
            while (!text.IsEmpty && text[^1] is (byte)' ' or (byte)'\t')
                text = text[..^1];
            return text;
        }
    }
}

internal sealed class DxfRecord(string type, int position, string section, DxfRecord? block)
{
    public string Type { get; } = type;
    public string Section { get; } = section;
    public int Position { get; } = position;
    public DxfRecord? Block { get; } = block;
    public ulong? Handle { get; private set; }
    public ulong? Owner { get; private set; }
    public RawField<ulong> ExtensionDictionary { get; private set; }
    public IReadOnlyDictionary<string, ulong>? DictionaryEntries => dictionaryEntries;
    public bool InvalidDictionary => invalidDictionary || pendingDictionaryEntry is not null;
    public string? Name { get; private set; }
    public string? Layer { get; private set; }
    public string? Layout { get; private set; }
    public bool? Invisible { get; private set; }
    public int? PaperSpace { get; private set; }
    public int? Flags { get; private set; }
    public bool AttributesFollow { get; private set; }
    public DxfRecord? SequenceEnd { get; set; }
    public int? InvalidGroup { get; private set; }
    public DxfRepeatedGeometry? RepeatedGeometry { get; } = type is "LWPOLYLINE" or "SPLINE" ? new(type == "LWPOLYLINE") : null;
    private readonly DxfSubclassMarkers? markers = DxfSubclassMarkers.For(type);
    public bool HasSubclassMarkers => markers?.Satisfied != false;
    public bool HasSubclassGroup => subclass is not null;
    private List<DxfRecord>? children;
    private HashSet<int>? fields;
    private List<double>? clipMatrixGroups;
    private Dictionary<int, double>? sourceNumbers;
    private List<(int Code, ulong Target, bool InControl)>? references;
    private Dictionary<string, ulong>? dictionaryEntries;
    private string? pendingDictionaryEntry;
    private bool invalidDictionary;
    private bool repeatedExtensionDictionary;
    private bool readExtensionHandle;
    private bool readHandle;
    public IReadOnlyList<DxfRecord> Children => children is null ? [] : children;
    public IReadOnlyList<double> ClipMatrixGroups => clipMatrixGroups is null ? [] : clipMatrixGroups;
    public void AddChild(DxfRecord child) => (children ??= []).Add(child);
    public bool HasGroup(int code) => fields?.Contains(code) == true;
    public IReadOnlyList<(int Code, ulong Target, bool InControl)> References => references is null ? [] : references;

    public void AddReference(int code, ulong target, bool inControl, CadReadBudget budget)
    {
        budget.Charge(1, 24);
        (references ??= []).Add((code, target, inControl));
    }

    public void DeclareExtensionDictionary()
    {
        repeatedExtensionDictionary |= ExtensionDictionary.Presence != RawPresence.Missing;
        ExtensionDictionary = RawField<ulong>.Unavailable;
    }

    public void MarkExtensionDictionaryUnavailable() => ExtensionDictionary = RawField<ulong>.Unavailable;

    public void ReadExtensionDictionary(ref DxfSource.PairCursor cursor)
    {
        ExtensionDictionary = !repeatedExtensionDictionary && !readExtensionHandle &&
            cursor.TryHandle(out ulong target) && target != 0
            ? RawField<ulong>.Stored(target) : RawField<ulong>.Unavailable;
        readExtensionHandle = true;
    }

    // Groups that ACadSharp 3.8.60 drops from some records. See the DXF contract in CAD_IMPORT.md.
    public bool TrySourceNumber(int code, out double value)
    {
        value = default;
        return sourceNumbers?.TryGetValue(code, out value) == true;
    }

    public double SourceNumber(int code, double absent = 0) => TrySourceNumber(code, out double value) ? value : absent;

    // The placement of a pre-R13 INSERT, which that format writes without subclass markers. Repeated and unreadable
    // groups and zero scales are invalid already; this adds the missing and out-of-range ones.
    public int? InsertPlacementIssue
    {
        get
        {
            // A normal has a format default only as a whole.
            bool normal = TrySourceNumber(210, out _) || TrySourceNumber(220, out _) || TrySourceNumber(230, out _);
            ReadOnlySpan<int> required = normal ? [10, 20, 210, 220, 230] : [10, 20];
            foreach (int group in required)
                if (!TrySourceNumber(group, out _))
                    return group;
            foreach (int group in (ReadOnlySpan<int>)[70, 71])
                if (SourceNumber(group, 1) is < 1 or > short.MaxValue)
                    return group;
            return null;
        }
    }

    // Replaces every placement value of a decoded INSERT. Only absent optional groups take their format default.
    public RawInsert PlaceInsert(RawInsert decoded) => decoded with
    {
        InsertionPoint = new(SourceNumber(10), SourceNumber(20), SourceNumber(30)),
        Scale = new(SourceNumber(41, 1), SourceNumber(42, 1), SourceNumber(43, 1)),
        Rotation = new(SourceNumber(50) * (Math.PI / 180)),
        Normal = new(SourceNumber(210), SourceNumber(220), SourceNumber(230, 1)),
        Columns = (int)SourceNumber(70, 1),
        Rows = (int)SourceNumber(71, 1),
        ColumnSpacing = SourceNumber(44),
        RowSpacing = SourceNumber(45),
    };

    public int? MissingRequiredGroup
    {
        get
        {
            ReadOnlySpan<int> required = Type switch
            {
                "LINE" => [10, 20, 11, 21],
                // The normal has a format default only as a whole.
                "ARC" => HasGroup(210) || HasGroup(220) || HasGroup(230)
                    ? [10, 20, 40, 50, 51, 210, 220, 230] : [10, 20, 40, 50, 51],
                "CIRCLE" => [10, 20, 40],
                "ELLIPSE" => [10, 20, 11, 21, 40, 41, 42],
                _ => [],
            };
            foreach (int group in required)
                if (!HasGroup(group))
                    return group;
            return null;
        }
    }
    public RawField<double> Measurement { get; private set; }
    public RawField<string> DimensionText { get; private set; }
    private string? subclass;

    public void Read(ref DxfSource.PairCursor cursor, CadReadBudget budget)
    {
        int code = cursor.Code;
        if (code == 100)
        {
            subclass = cursor.Text();
            markers?.Marker(subclass);
            return;
        }
        markers?.Group(code);
        if (Type is "DICTIONARY" or "ACDBDICTIONARYWDFLT")
        {
            if (code == 3)
            {
                invalidDictionary |= pendingDictionaryEntry is not null;
                pendingDictionaryEntry = KeepText(ref cursor, budget);
            }
            else if (code is 350 or 360)
            {
                budget.Charge(1, 0);
                if (pendingDictionaryEntry is not { Length: > 0 } key ||
                    !cursor.TryHandle(out ulong target) || target == 0 ||
                    !(dictionaryEntries ??= new(StringComparer.OrdinalIgnoreCase)).TryAdd(key, target))
                    invalidDictionary = true;
                pendingDictionaryEntry = null;
            }
        }
        if (code is 5 or 105 or 330)
        {
            if (!cursor.TryHandle(out ulong handle))
                InvalidGroup ??= code;
            else if (code is 5 or 105)
            {
                if (readHandle)
                    InvalidGroup ??= code;
                readHandle = true;
                Handle = handle;
            }
            else
                Owner ??= handle;
        }
        else if (code == 2 && Type is "BLOCK" or "BLOCK_RECORD" or "INSERT" or "DIMENSION" or "TABLE" or "STYLE")
            Name = KeepText(ref cursor, budget);
        else if (code == 8)
            Layer = KeepText(ref cursor, budget);
        else if (code == 410)
            Layout = KeepText(ref cursor, budget);
        else if (code is 60 or 66 or 67 or 70 && cursor.TryNumber(out double flag))
        {
            switch (code)
            {
                case 60: Invisible = flag != 0; break;
                case 66: AttributesFollow = flag == 1; break;
                case 67: PaperSpace = (int)flag; break;
                case 70: Flags = (int)flag; break;
            }
        }

        if (Type == "SPLINE" && subclass is null or "AcDbSpline" &&
                code is 12 or 22 or 32 or 13 or 23 or 33 or 41 or 42 or 43 or 44 or 210 or 220 or 230 ||
            Type is "LINE" or "ARC" or "CIRCLE" or "ELLIPSE" && code is 10 or 20 or 11 or 21 or 40 or 41 or 42 or 50 or 51 ||
            Type == "ARC" && code is 210 or 220 or 230 ||
            Type is "LINE" or "ARC" or "CIRCLE" or "INSERT" && code is 30 or 31)
            (fields ??= []).Add(code);

        if (Type == "DIMENSION" && subclass is null or "AcDbDimension")
        {
            if (code == 42)
                Measurement = Measurement.Presence == RawPresence.Missing && cursor.TryNumber(out double measurement)
                    ? RawField<double>.Stored(measurement) : RawField<double>.Unavailable;
            if (code == 1)
            {
                string? value = cursor.ExactText();
                budget.Text(value);
                DimensionText = DimensionText.Presence == RawPresence.Missing && value is not null
                    ? RawField<string>.Stored(value) : RawField<string>.Unavailable;
            }
        }

        if (Type == "SPATIAL_FILTER" && subclass == "AcDbSpatialFilter" && code == 40)
        {
            if (ClipMatrixGroups.Count < 26 && cursor.TryNumber(out double value))
                (clipMatrixGroups ??= []).Add(value);
            else
                InvalidGroup ??= 40;
        }

        if (Type == "VERTEX" && code is 10 or 20 or 30 && !(fields ??= []).Add(code))
            InvalidGroup ??= code;

        if (Section is "BLOCKS" or "ENTITIES" && cursor.IsNumeric)
        {
            bool validNumber = cursor.TryNumber(out double numeric);
            bool validGroup = RepeatedGeometry?.Accept(code, validNumber ? numeric : double.NaN, subclass) != false;
            if (code == 38)
            {
                elevationGroups++;
                Elevation = validNumber ? numeric : double.NaN;
            }
            if (!validNumber || !validGroup || IsInvalidGeometryValue(code, numeric))
                InvalidGroup ??= code;
            else if (IsSourceNumber(code) && !(sourceNumbers ??= []).TryAdd(code, numeric))
                InvalidGroup ??= code;
        }
    }

    // Group 38, the elevation of drawings before R11. ACadSharp 3.8.60 applies it to LWPOLYLINE only.
    public double Elevation { get; private set; }
    private int elevationGroups;
    public bool HasIgnoredElevation => Type != "LWPOLYLINE" && (elevationGroups > 1 || Elevation != 0);
    // A single elevation can stand for Z coordinates only where the record stores none.
    public bool ElevationReplacesDepth => elevationGroups == 1 && !HasGroup(30) && !HasGroup(31);

    // A repeated kept group is ambiguous. INSERT and DIMENSION groups are kept only without subclass markers.
    private bool IsSourceNumber(int code) => Type == "ARC"
        ? code is 10 or 20 or 30 or 39 or 40 or 50 or 51 or 210 or 220 or 230
        : subclass is null && IsLegacyField(code);

    private bool IsLegacyField(int code) => Type switch
    {
        "INSERT" => code is 10 or 20 or 30 or 41 or 42 or 43 or 44 or 45 or 50 or 70 or 71 or 210 or 220 or 230,
        "DIMENSION" => code is 13 or 23 or 33 or 14 or 24 or 34,
        _ => false,
    };

    private bool IsInvalidGeometryValue(int code, double value) => (Type, code) switch
    {
        ("ARC" or "CIRCLE", 40) => value <= 0,
        ("ELLIPSE", 40) => value is <= 0 or > 1,
        ("INSERT", 41 or 42 or 43) => value == 0,
        _ => false,
    };

    private static string? KeepText(ref DxfSource.PairCursor cursor, CadReadBudget budget) =>
        budget.Text(cursor.SourceText());

    public RawOrigin Origin(bool uniqueHandle) => new(Type,
        Handle is > 0 && uniqueHandle ? RawField<ulong>.Stored(Handle.Value)
            : Handle is > 0 ? new RawField<ulong>(RawPresence.Unavailable, Handle.Value) : default,
        Owner is { } owner ? RawField<ulong>.Stored(owner) : default, Position);
}
