using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Xunit;
using Path = System.IO.Path;

namespace SpanDraft.Tests;

// AssetLoader reads Avalonia resources from the built application assembly.
[Collection("Avalonia")]
public sealed class GeneratedIconTests : DesktopIconTestSupport
{

    private static string Repository([CallerFilePath] string source = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "../.."));

    [Fact]
    public void MonochromeResourcesPreserveEverySourcePathAndLoadWithinItsViewBox()
    {
        using var environment = new DesktopControlEnvironment();
        var icons = Path.Combine(Repository(), "src", "SpanDraft.Desktop", "Assets", "Icons");
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (var family in new[] { "Fluent", "Own" })
        {
            var files = Directory.GetFiles(Path.Combine(icons, family), "*.svg");
            Assert.NotEmpty(files);
            var resources = XDocument.Load(Path.Combine(icons, "Generated", family + "Icons.axaml")).Root!.Elements().ToArray();
            Assert.Equal(files.Length, resources.Length);
            var keys = new HashSet<string>();
            foreach (var file in files)
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (family == "Fluent") name = name.Replace("ic_fluent_", "").Replace("_16_regular", "").Replace("_20_regular", "").Replace("_24_regular", "");
                var key = family + "Icon." + string.Concat(name.Split('-', '_').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
                Assert.True(keys.Add(key), key);
                var resource = Assert.Single(resources, e => (string?)e.Attribute(x + "Key") == key);
                Assert.Equal("StreamGeometry", resource.Name.LocalName);
                var svg = XDocument.Load(file).Root!;
                var path = Assert.Single(svg.Elements());
                var rule = (string?)path.Attribute("fill-rule") ?? (string?)svg.Attribute("fill-rule");
                Assert.Equal((rule == "evenodd" ? "F0 " : "F1 ") + (string?)path.Attribute("d"), resource.Value);
                var geometry = Resource<StreamGeometry>(key);
                var bounds = geometry.Bounds;
                var width = double.Parse((string)svg.Attribute("width")!, System.Globalization.CultureInfo.InvariantCulture);
                var height = double.Parse((string)svg.Attribute("height")!, System.Globalization.CultureInfo.InvariantCulture);
                Assert.True(bounds.Width > 0 && bounds.Height > 0 && bounds.X >= 0 && bounds.Y >= 0 && bounds.Right <= width && bounds.Bottom <= height,
                    $"{key}: {bounds} outside {width} x {height}");
            }
        }
    }

    [Theory]
    [InlineData("<g/>")]
    [InlineData("<path d='M0 0L1 1' fill='#212121' transform='scale(2)'/>")]
    [InlineData("<path d='M0 0L1 1' fill='#212121' stroke='red'/>")]
    [InlineData("<path d='M0 0L1 1' fill='#212121' opacity='0.5'/>")]
    [InlineData("<path d='M0 0L1 1' fill='url(#paint)'/>")]
    [InlineData("<path d='M0 0L1 1' fill='#12345 '/>")]
    [InlineData("<path d='M0 0L1 1' fill='#212121' fill-rule='inherit'/>")]
    [InlineData("<path d='M0 0L1 1' fill='#212121'/><path d='M1 1' fill='#212121'/>")]
    public void MonochromeInputRejectsUnsupportedSvg(string child)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, $"<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16' viewBox='0 0 16 16'>{child}</svg>");
            var error = Assert.Throws<InvalidOperationException>(() => MonochromeSvg.Read(file));
            Assert.Contains(file, error.Message);
            Assert.Contains("Unsupported monochrome SVG", error.Message);
        }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData("transform='scale(2)' viewBox='0 0 16 16'")]
    [InlineData("style='opacity:0.5' viewBox='0 0 16 16'")]
    [InlineData("viewBox='1 0 16 16'")]
    [InlineData("viewBox='0 0 32 32'")]
    public void MonochromeInputRejectsUnsupportedRootProperties(string attributes)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, $"<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16' {attributes}><path d='M0 0L1 1' fill='#212121'/></svg>");
            Assert.Throws<InvalidOperationException>(() => MonochromeSvg.Read(file));
        }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData("", "", "F1 ")]
    [InlineData(" fill-rule='nonzero'", "", "F1 ")]
    [InlineData(" fill-rule='evenodd'", "", "F0 ")]
    [InlineData(" fill-rule='evenodd'", " fill-rule='nonzero'", "F1 ")]
    [InlineData("", " fill-rule='evenodd'", "F0 ")]
    public void MonochromeInputPreservesFillRulesAndPathData(string rootRule, string pathRule, string prefix)
    {
        var file = Path.GetTempFileName();
        const string data = "M1 2L3.123456789 4z";
        try
        {
            File.WriteAllText(file, $"<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16' viewBox='0 0 16 16'{rootRule}><path d='{data}' fill='#212121'{pathRule}/></svg>");
            Assert.Equal(prefix + data, MonochromeSvg.Read(file));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ToolbarSourcesHaveNoTextFontsOrExternalReferences()
    {
        var files = Directory.GetFiles(Path.Combine(Repository(), "src", "SpanDraft.Desktop", "Assets", "Icons", "Toolbar"), "*.svg");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var svg = XDocument.Load(file);
            Assert.DoesNotContain(svg.Descendants(), e => e.Name.LocalName is "text" or "tspan" or "textPath" ||
                e.Name.LocalName.StartsWith("font", StringComparison.OrdinalIgnoreCase));
            var content = string.Join("\n", svg.Descendants().Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => a.ToString())
                .Concat(svg.DescendantNodes().OfType<XText>().Select(t => t.Value)));
            Assert.DoesNotMatch(@"(?i)\bfont\b|(?:https?:)?//", content);
        }

    }

    [Fact]
    public void ProductContainsNativeResourcesWithoutSvgAssembliesOrEmbeddedSources()
    {
        var desktop = typeof(SpanDraft.Desktop.App).Assembly;
        Assert.DoesNotContain(desktop.GetReferencedAssemblies(), a => a.Name!.StartsWith("Svg", StringComparison.OrdinalIgnoreCase));
        var assets = AssetLoader.GetAssets(new Uri("avares://SpanDraft.Desktop/Assets/Icons/"), null).ToArray();
        Assert.DoesNotContain(assets, uri => uri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("SpanDraft.ico")]
    [InlineData("app-icon-1024.png")]
    public void EmbeddedAppIconsMatchTheCurrentSourceAssets(string name)
    {
        using var stream = AssetLoader.Open(new Uri("avares://SpanDraft.Desktop/Assets/AppIcon/" + name));
        using var embedded = new MemoryStream();
        stream.CopyTo(embedded);
        Assert.Equal(File.ReadAllBytes(Path.Combine(Repository(), "src", "SpanDraft.Desktop", "Assets", "AppIcon", name)), embedded.ToArray());
    }
}
