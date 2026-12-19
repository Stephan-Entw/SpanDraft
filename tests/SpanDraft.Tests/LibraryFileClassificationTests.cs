using System.Text;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// Every unreadable user library file is classified, because each class has a different way out: only a damaged file
/// is ever replaced (by a restore or an empty start), a foreign or newer file never is, and an access failure is retried.
/// </summary>
public sealed class LibraryFileClassificationTests
{
    private static LibraryFormatException Read(bool material, string text) => Read(material, Encoding.UTF8.GetBytes(text));

    private static LibraryFormatException Read(bool material, byte[] bytes) => material
        ? Assert.Throws<LibraryFormatException>(() => MaterialLibraryCodec.Deserialize(bytes))
        : Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(bytes));

    private static string Format(bool material) => material ? MaterialLibraryCodec.Format : SectionLibraryCodec.Format;
    private static int Current(bool material) => material ? MaterialLibraryCodec.Version : SectionLibraryCodec.Version;

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(false, "   ")]
    [InlineData(true, "{")]
    [InlineData(false, "{ \"format\": \"SpanDraft.SectionLibrary\", \"formatVersion\": 2, \"groups\": [")]
    [InlineData(true, "{ \"format\": \"SpanDraft.MaterialLibrary\" ")]
    public void TextThatIsNoJsonIsDamage(bool material, string text) =>
        Assert.Equal(LibraryDataProblem.Damaged, Read(material, text).Problem);

    [Theory]
    [InlineData(false, "[]")]
    [InlineData(true, "42")]
    [InlineData(false, "\"text\"")]
    [InlineData(true, "null")]
    [InlineData(false, "{}")]
    [InlineData(true, "{ \"formatVersion\": 1, \"entries\": [] }")]
    [InlineData(false, "{ \"format\": 7, \"formatVersion\": 2 }")]
    [InlineData(true, "{ \"format\": \"SpanDraft.Project\", \"formatVersion\": 10 }")]
    [InlineData(false, "{ \"format\": \"spandraft.sectionlibrary\", \"formatVersion\": 2, \"groups\": [], \"entries\": [] }")]
    public void WellFormedJsonOfAnotherFormatIsForeign(bool material, string text) =>
        Assert.Equal(LibraryDataProblem.ForeignFormat, Read(material, text).Problem);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOtherUserLibraryAndTheBuiltInCatalogAreForeign(bool material)
    {
        var other = material ? SectionLibraryCodec.Serialize(new([new("Fixture section", SectionTestShapes.Shape(4))]))
            : MaterialLibraryCodec.Serialize(new([MaterialEntry()]));
        Assert.Equal(LibraryDataProblem.ForeignFormat, Read(material, other).Problem);
        if (material)
            Assert.Equal(LibraryDataProblem.ForeignFormat, Read(true, Bytes(MaterialJson(catalog: true))).Problem);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 99)]
    [InlineData(true, 99)]
    public void TheExpectedFormatInAHigherVersionIsNewer(bool material, int above)
    {
        foreach (int version in new[] { Current(material) + above, int.MaxValue })
            Assert.Equal(LibraryDataProblem.NewerVersion,
                Read(material, $"{{ \"format\": \"{Format(material)}\", \"formatVersion\": {version} }}").Problem);
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(false, ", \"formatVersion\": \"2\"")]
    [InlineData(true, ", \"formatVersion\": 1.5")]
    [InlineData(false, ", \"formatVersion\": 0")]
    [InlineData(true, ", \"formatVersion\": -1")]
    [InlineData(false, ", \"formatVersion\": 99999999999")]
    [InlineData(true, ", \"formatVersion\": null")]
    public void AMissingInvalidOrOlderUnknownVersionBehindTheFormatNameIsDamage(bool material, string version) =>
        Assert.Equal(LibraryDataProblem.Damaged, Read(material, $"{{ \"format\": \"{Format(material)}\"{version} }}").Problem);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidValuesInASupportedVersionAreDamage(bool material)
    {
        string json = material ? Encoding.UTF8.GetString(Bytes(MaterialJson())).Replace("123456789.01234567", "-1")
            : Encoding.UTF8.GetString(SectionLibraryCodec.Serialize(new([new("Fixture section", SectionTestShapes.Shape(4, r: .5))])))
                .Replace("\"radius\": 0.5", "\"radius\": -1");
        Assert.Equal(LibraryDataProblem.Damaged, Read(material, json).Problem);
        // Negative control: the unmodified file is valid.
        if (material) MaterialLibraryCodec.Deserialize(Bytes(MaterialJson()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidUtf8AndLoneSurrogatesInTheHeaderAreDamage(bool material)
    {
        var valid = material ? MaterialLibraryCodec.Serialize(new([MaterialEntry()]))
            : SectionLibraryCodec.Serialize(new([new("Fixture section", SectionTestShapes.Shape(4))]));
        var invalidByte = valid.ToArray();
        invalidByte[invalidByte.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Format(material)))] = 0xFC;
        Assert.Equal(LibraryDataProblem.Damaged, Read(material, invalidByte).Problem);
        var surrogate = Encoding.UTF8.GetString(valid).Replace($"\"{Format(material)}\"", "\"\\uD800\"");
        Assert.Equal(LibraryDataProblem.Damaged, Read(material, surrogate).Problem);
    }

    [Theory]
    [InlineData("damaged", LibraryFailureKind.Damaged)]
    [InlineData("foreign", LibraryFailureKind.ForeignFormat)]
    [InlineData("newer", LibraryFailureKind.NewerVersion)]
    [InlineData("io", LibraryFailureKind.Access)]
    [InlineData("denied", LibraryFailureKind.Access)]
    public async Task BothServicesPublishTheClassifiedFailureAndWriteNothing(string content, LibraryFailureKind expected)
    {
        var files = new Files();
        foreach (var (path, material) in new[] { ("materials", true), ("sections", false) })
            files.Data[path] = Encoding.UTF8.GetBytes(content switch
            {
                "damaged" => "{",
                "foreign" => "{ \"format\": \"SpanDraft.Project\", \"formatVersion\": 10 }",
                _ => $"{{ \"format\": \"{Format(material)}\", \"formatVersion\": {Current(material) + 1} }}"
            });
        files.BeforeRead = content switch
        {
            "io" => _ => throw new IOException("Injected read failure."),
            "denied" => _ => throw new UnauthorizedAccessException("Injected denial."),
            _ => null
        };
        var services = TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections"), load: false);

        await WaitFor(services.InitializeAsync());

        Assert.Equal(expected, services.Materials.State.Failure?.Kind);
        Assert.Equal(expected, services.Sections.State.Failure?.Kind);
        Assert.False(services.Materials.CanMutate); Assert.False(services.Sections.CanMutate);
        Assert.NotNull(services.Materials.BuiltIns);
        Assert.Empty(files.Writes);
    }
}
