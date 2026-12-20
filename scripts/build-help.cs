#:property PublishAot=false

using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Xml.Linq;

if (args.Length > 1 || (args.Length == 1 && args[0] != "--no-regenerate-assets"))
{
#if HELP_BUILD_PROJECT
    Console.Error.WriteLine("Usage: dotnet SpanDraft.HelpBuild.dll [--no-regenerate-assets]");
#else
    Console.Error.WriteLine("Usage: dotnet run --file scripts/build-help.cs [-- --no-regenerate-assets]");
#endif
    return 1;
}

string root = Path.GetFullPath(Path.Combine(ScriptDirectory(), ".."));
string help = Path.Combine(root, "help"), site = Path.Combine(help, "site"), work = Path.Combine(help, ".build");
string fonts = Path.Combine(root, "src", "SpanDraft.Desktop", "Assets", "Fonts");
string[] fontFiles = ["IBMPlexSans-Regular.ttf", "IBMPlexSans-Italic.ttf", "IBMPlexSans-SemiBold.ttf",
    "IBMPlexSans-SemiBoldItalic.ttf", "IBMPlexMono-Regular.ttf", "NOTICE.txt", "OFL.txt"];
// The wordmark font of the header belongs to the manual only and comes with the help assets.
string[] wordmarkFontFiles = ["oxanium-latin-500-normal.woff2", "Oxanium-OFL.txt"];
string[] shared = ["koordinaten", "querschnitt-achsen", "lager-einspannung", "lager-festlager", "lager-loslager", "lager-wegfeder", "lager-drehfeder", "lager-gelenk",
    "punktkraft-vorzeichen", "punktmoment-vorzeichen", "streckenlast-vorzeichen"];
string[] localized = ["beispiel-lagerung", "beispiel-belastung", "diagramm-durchbiegung", "diagramm-querkraft", "diagramm-biegemoment",
    "beispiel-kragarm", "beispiel-welle"];
string[] names = [.. shared, .. localized];
// The bundled examples (tools/SpanDraft.HelpAssets/HelpExamples.cs) and the page whose example section links each of them.
(string Id, string De, string En)[] examples =
[
    ("einfeldtraeger", "beispiele/einfeldtraeger.md", "getting-started/first-calculation.md"),
    ("kragarm", "beispiele/kragarm.md", "model/loads.md"),
    ("abgesetzte-welle", "beispiele/abgesetzte-welle.md", "model/material-cross-section.md")
];
try
{
    var definition = JsonSerializer.Deserialize<HelpPages>(File.ReadAllText(Path.Combine(help, "pages.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    string[] languages = ["de", "en"];
    // Each language has its own page tree. Every page names its partner in the other language for the language switch;
    // until both manuals have the same structure, several pages may share one partner.
    var leaves = languages.ToDictionary(language => language, language => new[] { definition.Languages[language].Home }
        .Concat(definition.Languages[language].Nav.SelectMany(node => node.Leaves())).ToArray());
    foreach (string language in languages)
        foreach (var leaf in leaves[language])
            if (leaf.Page is null || leaf.Partner is null || !leaves[Other(language)].Any(candidate => candidate.Page == leaf.Partner))
                throw new InvalidOperationException($"The {language} page {leaf.Page ?? leaf.Title} has no valid language partner.");
    string zensical = ResolveZensical(help);
    string assetCommand = args.Length == 0 ? "--generate" : "--check";
    string assetRoot = Path.Combine(help, "assets");
#if HELP_BUILD_PROJECT
    // MSBuild builds and copies the renderer. Keep rendering in its own process.
    await Run(root, "dotnet", Path.Combine(AppContext.BaseDirectory, "SpanDraft.HelpAssets.dll"), assetCommand, assetRoot);
    // The program screenshots need the headless platform, which the technical renderers do not set up: a second process.
    if (args.Length == 0)
        foreach (var command in new[] { "--screenshots", "--screenshots-en" })
            await Run(root, "dotnet", Path.Combine(AppContext.BaseDirectory, "SpanDraft.HelpAssets.dll"), command, assetRoot);
#else
    await Run(root, "dotnet", "run", "--project", Path.Combine(root, "tools", "SpanDraft.HelpAssets"),
        "--configuration", "Release", "--", assetCommand, assetRoot);
    if (args.Length == 0)
        foreach (var command in new[] { "--screenshots", "--screenshots-en" })
            await Run(root, "dotnet", "run", "--project", Path.Combine(root, "tools", "SpanDraft.HelpAssets"),
                "--configuration", "Release", "--", command, assetRoot);
#endif
    RequirePngAssets(Path.Combine(help, "assets", "shared"), shared);
    foreach (string language in new[] { "de", "en" })
    {
        RequirePngAssets(Path.Combine(help, "assets", language), localized);
        RequireExampleAssets(Path.Combine(help, "assets", language, "examples"), examples.Select(e => e.Id).ToArray());
    }
    if (Directory.Exists(site)) Directory.Delete(site, true);
    if (Directory.Exists(work)) Directory.Delete(work, true);
    Directory.CreateDirectory(work);
    foreach (string name in wordmarkFontFiles) RequireFile(Path.Combine(help, "assets", "fonts", name));
    CopyTree(Path.Combine(help, "assets"), Path.Combine(site, "assets"));
    Directory.CreateDirectory(Path.Combine(site, "assets", "fonts"));
    foreach (string name in fontFiles)
    {
        RequireFile(Path.Combine(fonts, name));
        File.Copy(Path.Combine(fonts, name), Path.Combine(site, "assets", "fonts", name));
    }
    foreach (string language in new[] { "de", "en" })
    {
        string source = Path.Combine(help, "docs", language), staged = Path.Combine(work, language, "docs");
        string output = Path.Combine(site, language);
        string[] pages = Directory.GetFiles(source, "*.md", SearchOption.AllDirectories);
        var navigated = leaves[language].Select(leaf => leaf.Page + ".md").ToHashSet(StringComparer.Ordinal);
        if (navigated.Count != leaves[language].Length || !navigated.SetEquals(pages.Select(page => Path.GetRelativePath(source, page).Replace('\\', '/'))))
            throw new InvalidOperationException($"The navigation does not cover the {language} manual exactly once.");
        foreach (string page in pages) ValidateMath(File.ReadAllText(page), page);
        CopyTree(source, staged);
        // Keep the manual's shape key in sync with the desktop form selector.
        {
            string icons = Path.Combine(root, "src", "SpanDraft.Desktop", "Assets", "Icons", "Own");
            string forms = Directory.CreateDirectory(Path.Combine(staged, "assets", "forms")).FullName;
            foreach (string icon in Directory.EnumerateFiles(icons, "section_*.svg"))
                File.Copy(icon, Path.Combine(forms, Path.GetFileName(icon)), overwrite: true);
        }
        PlaceScreenshots(staged, Path.Combine(help, "assets", language, "screenshots"));
        foreach (var leaf in leaves[language])
        {
            var pair = Pair(language, leaf);
            string stagedPage = Path.Combine(staged, leaf.Page + ".md");
            string alternates = $"""
                ---
                spandraft_languages:
                  - name: Deutsch
                    lang: de
                    link: ../de/{pair.De + ".html"}
                  - name: English
                    lang: en
                    link: ../en/{pair.En + ".html"}
                ---
                """;
            File.WriteAllText(stagedPage, alternates + "\n\n" + File.ReadAllText(stagedPage));
        }
        foreach (string folder in new[] { "js", "stylesheets" }) CopyTree(Path.Combine(help, "shared", folder), Path.Combine(staged, folder));
        File.Copy(Path.Combine(help, "assets", "shared", "help-components.css"), Path.Combine(staged, "stylesheets", "help-components.css"));
        var images = CopyHelpImages(help, staged, language);
        // The Markdown links an example file relative to the page, so Zensical resolves it in --strict mode.
        CopyTree(Path.Combine(help, "assets", language, "examples"), Path.Combine(staged, "assets", "examples"));
        string config = File.ReadAllText(Path.Combine(help, "zensical.toml"))
            .Replace("{{title}}", language == "de" ? "SpanDraft – Benutzerhandbuch" : "SpanDraft – User Manual")
            .Replace("{{docs}}", $".build/{language}/docs").Replace("{{site}}", $"site/{language}")
            .Replace("{{language}}", language).Replace("{{navigation}}", Navigation(definition.Languages[language]));
        // Keep the config in help/: Zensical resolves all paths against its config directory.
        string configPath = Path.Combine(help, $".zensical-{language}.toml");
        try
        {
            File.WriteAllText(configPath, config);
            await Run(help, zensical, "build", "--clean", "--strict", "--config-file", configPath);
        }
        finally { File.Delete(configPath); }
        foreach (string page in pages)
            RequireFile(Path.Combine(output, Path.ChangeExtension(Path.GetRelativePath(source, page), ".html")));
        foreach (string html in Directory.GetFiles(output, "*.html", SearchOption.AllDirectories))
        {
            string content = File.ReadAllText(html);
            // Only technical PNGs move; the theme's own assets and offline search stay language-local.
            content = Regex.Replace(content, "(?<prefix>\\b(?:src|href)=[\"'])(?<url>[^\"']+\\.png)(?<suffix>[\"'])", match =>
            {
                string url = WebUtility.HtmlDecode(match.Groups["url"].Value);
                string oldPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(html)!, Uri.UnescapeDataString(url)));
                string key = Path.GetRelativePath(Path.Combine(output, "assets"), oldPath);
                if (!images.TryGetValue(key, out string? area)) return match.Value;
                string asset = Path.Combine(site, "assets", area, key);
                return match.Groups["prefix"].Value + Path.GetRelativePath(Path.GetDirectoryName(html)!, asset).Replace('\\', '/') + match.Groups["suffix"].Value;
            });
            content = RewriteExampleLinks(content, html, output, Path.Combine(site, "assets", language, "examples"), language,
                examples.Select(e => e.Id).ToArray());
            File.WriteAllText(html, content);
        }
        foreach (string image in images.Keys) File.Delete(Path.Combine(output, "assets", image));
        Directory.Delete(Path.Combine(output, "assets", "examples"), true);
        foreach (string resource in new[] { "spandraft-help.js", "iframe-worker-shim.js", "iframe-worker-LICENSE.txt" })
            RequireFile(Path.Combine(output, "js", resource));
    }
    ValidateSite(site, names);
    WriteHelpTargets(site, leaves, definition.Targets);
    foreach (string language in new[] { "de", "en" })
        ValidateExampleLinks(Path.Combine(site, language), Path.Combine(site, "assets", language, "examples"),
            examples.ToDictionary(e => e.Id, e => Path.ChangeExtension(language == "de" ? e.De : e.En, ".html")));
    foreach (string name in fontFiles)
        if (!File.ReadAllBytes(Path.Combine(fonts, name)).AsSpan()
            .SequenceEqual(File.ReadAllBytes(Path.Combine(site, "assets", "fonts", name))))
            throw new InvalidOperationException($"Altered bundled help font resource: {name}");
    foreach (string name in wordmarkFontFiles)
        if (!File.ReadAllBytes(Path.Combine(help, "assets", "fonts", name)).AsSpan()
            .SequenceEqual(File.ReadAllBytes(Path.Combine(site, "assets", "fonts", name))))
            throw new InvalidOperationException($"Altered bundled help font resource: {name}");
    foreach (string language in new[] { "de", "en" })
    {
        string stylesheet = Path.Combine(site, language, "stylesheets", "fonts.css");
        RequireFile(stylesheet);
        if (!File.ReadAllBytes(stylesheet).AsSpan()
            .SequenceEqual(File.ReadAllBytes(Path.Combine(help, "shared", "stylesheets", "fonts.css"))))
            throw new InvalidOperationException($"Altered help font definitions: {stylesheet}");
        foreach (string html in Directory.GetFiles(Path.Combine(site, language), "*.html", SearchOption.AllDirectories))
        {
            bool linked = Regex.Matches(File.ReadAllText(html), "<link\\b[^>]*>", RegexOptions.IgnoreCase)
                .Any(tag => Regex.Matches(tag.Value, "\\bhref=[\"'](?<url>[^\"']+)[\"']", RegexOptions.IgnoreCase)
                    .Any(reference => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(html)!,
                        WebUtility.HtmlDecode(reference.Groups["url"].Value))) == stylesheet));
            if (!linked) throw new InvalidOperationException($"Missing local font stylesheet in {html}");
        }
    }
    foreach (string language in languages)
        foreach (var leaf in leaves[language])
        {
            var pair = Pair(language, leaf);
            ValidateLanguageSwitch(Path.Combine(site, language, leaf.Page + ".html"),
                language, Path.Combine(site, "de", pair.De + ".html"), Path.Combine(site, "en", pair.En + ".html"));
        }
    Console.WriteLine($"Offline help validated: DE {leaves["de"].Length} and EN {leaves["en"].Length} pages, context targets, three example links each, page-preserving language switches, links, MathML, bundled Plex and wordmark fonts and local runtime resources.");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Help build failed: {error.Message}");
    return 1;
}
static string Other(string language) => language == "de" ? "en" : "de";
static (string De, string En) Pair(string language, HelpNode leaf) => language == "de" ? (leaf.Page!, leaf.Partner!) : (leaf.Partner!, leaf.Page!);
static string Navigation(HelpManual manual)
{
    static string Quote(string text) => JsonSerializer.Serialize(text,
        new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    static string Node(HelpNode node) => node.Pages is null
        ? $$""" { {{Quote(node.Title)}} = {{Quote(node.Page + ".md")}} } """
        : "{ " + Quote(node.Title) + " = [\n" + string.Join(",\n", node.Pages.Select(Node)) + "\n] }";
    return "nav = [\n" + string.Join(",\n", new[] { manual.Home }.Concat(manual.Nav).Select(Node)) + "\n]";
}

// Completes the program screenshots (help/assets/<language>/screenshots, rendered by tools/SpanDraft.HelpAssets):
// each image gets its display size from the PNG, and each label of a program window, data-anchor="<picture>#<area>",
// gets the anchor point of the real control from <picture>.json (percent of the picture).
static void PlaceScreenshots(string staged, string screenshots)
{
    var cache = new Dictionary<string, Dictionary<string, double[]>>(StringComparer.Ordinal);
    foreach (string page in Directory.GetFiles(staged, "*.md", SearchOption.AllDirectories))
    {
        string content = Regex.Replace(File.ReadAllText(page), "data-anchor=\"(?<shot>[a-z0-9-]+)#(?<id>[a-z0-9-]+)\"", match =>
        {
            string shot = match.Groups["shot"].Value, id = match.Groups["id"].Value;
            if (!cache.TryGetValue(shot, out var anchors))
            {
                string file = Path.Combine(screenshots, shot + ".json");
                RequireFile(file);
                cache[shot] = anchors = JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(file))!;
            }
            if (!anchors.TryGetValue(id, out var point) || point.Length != 2)
                throw new InvalidOperationException($"Unknown screenshot anchor {shot}#{id} in {page}");
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"style=\"--x:{point[0]}%;--y:{point[1]}%;--anchor-inline:{point[0]}cqi\"");
        });
        // Screenshots are rendered at twice the program size and shown at half their pixel size, so every picture appears as
        // large as in the program; the Markdown leaves the size to the PNG.
        content = Regex.Replace(content, "<img src=\"(?<url>[^\"]*screenshots/(?<shot>[a-z0-9-]+)\\.png)\"", match =>
        {
            string file = Path.Combine(screenshots, match.Groups["shot"].Value + ".png");
            RequireFile(file);
            byte[] header = File.ReadAllBytes(file)[16..24];
            int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(0, 4));
            int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4, 4));
            return $"<img src=\"{match.Groups["url"].Value}\" width=\"{(width + 1) / 2}\" height=\"{(height + 1) / 2}\"";
        });
        File.WriteAllText(page, content);
    }
}

static Dictionary<string, string> CopyHelpImages(string help, string staged, string language)
{
    var images = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (string area in new[] { "shared", language })
    {
        string source = Path.Combine(help, "assets", area);
        foreach (string file in Directory.EnumerateFiles(source, "*.png", SearchOption.AllDirectories))
        {
            string key = Path.GetRelativePath(source, file);
            string destination = Path.Combine(staged, "assets", key);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
            images[key] = area;
        }
    }
    return images;
}

static void WriteHelpTargets(string site, Dictionary<string, HelpNode[]> leaves, Dictionary<string, Dictionary<string, string>> targets)
{
    foreach (string language in new[] { "de", "en" })
    {
        var routes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, articles) in targets)
        {
            if (!Regex.IsMatch(id, "^[a-z0-9]+(?:-[a-z0-9]+)*$"))
                throw new InvalidOperationException($"Invalid help target ID: {id}");
            if (!articles.TryGetValue(language, out string? article) || !leaves[language].Any(leaf => leaf.Page == article))
                throw new InvalidOperationException($"Help target {id} names no {language} page of the navigation.");
            string page = article + ".html";
            string anchor = "help-" + id;
            string html = File.ReadAllText(Path.Combine(site, language, page));
            if (Regex.Matches(html, $"<span id=\"{anchor}\"></span>").Count != 1)
                throw new InvalidOperationException($"Missing or repeated help target {language}/{page}#{anchor}");
            routes.Add(id, page + "#" + anchor);
        }
        File.WriteAllText(Path.Combine(site, language, "targets.json"), JsonSerializer.Serialize(routes));
    }
}

static void ValidateLanguageSwitch(string file, string language, string germanPage, string englishPage)
{
    string content = File.ReadAllText(file);
    var switchMarkup = Regex.Match(content, "<div\\b[^>]*class=\"[^\"]*\\bspandraft-language-switch\\b[^\"]*\"[^>]*>.*?</div>", RegexOptions.Singleline);
    if (!switchMarkup.Success) throw new InvalidOperationException($"Missing language switch in {file}");
    var element = XElement.Parse(switchMarkup.Value);
    var links = element.Elements("a").ToArray();
    if (links.Length != 2 || (string?)element.Attribute("role") != "group"
        || (string?)element.Attribute("aria-label") != (language == "de" ? "Sprache des Handbuchs" : "Manual language"))
        throw new InvalidOperationException($"Invalid language switch in {file}");
    foreach (var (targetLanguage, target, label) in new[] { ("de", germanPage, "Deutsch"), ("en", englishPage, "English") })
    {
        var link = links.Single(a => (string?)a.Attribute("hreflang") == targetLanguage);
        string href = (string?)link.Attribute("href") ?? throw new InvalidOperationException($"Missing language link in {file}");
        if (link.Value.Trim() != label || (string?)link.Attribute("lang") != targetLanguage
            || (string?)link.Attribute("aria-current") != (language == targetLanguage ? "page" : null)
            || Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, href)) != Path.GetFullPath(target))
            throw new InvalidOperationException($"Incorrect {targetLanguage} language link in {file}");
    }
}
static void ValidateSite(string site, string[] names)
{
    foreach (string file in Directory.EnumerateFiles(site, "*", SearchOption.AllDirectories)
        .Where(f => Path.GetExtension(f) is ".html" or ".css"))
    {
        string content = File.ReadAllText(file);
        foreach (string name in names)
            if (content.Contains(name + ".svg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Obsolete SVG reference in {file}: {name}.svg");
        string styles = Path.GetExtension(file) == ".css" ? content : string.Join("\n",
            Regex.Matches(content, "<style\\b[^>]*>(.*?)</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline)
                .Select(m => m.Groups[1].Value));
        foreach (Match match in Regex.Matches(styles, "url\\(\\s*[\"']?(?<url>[^)\\s\"']+)|@import\\s+[\"'](?<url>[^\"']+)", RegexOptions.IgnoreCase))
            ValidateReference(file, match.Groups["url"].Value, site, runtime: true);
        if (Path.GetExtension(file) != ".html") continue;
        ValidateMath(content, file);
        foreach (Match tag in Regex.Matches(content, "<(?<tag>a|script|link|img|iframe|source)\\b[^>]*>", RegexOptions.IgnoreCase))
            foreach (Match reference in Regex.Matches(tag.Value, "\\b(?:src|href)=[\"'](?<url>[^\"']+)[\"']", RegexOptions.IgnoreCase))
                ValidateReference(file, reference.Groups["url"].Value, site, runtime: !tag.Groups["tag"].Value.Equals("a", StringComparison.OrdinalIgnoreCase));
    }
}
static void ValidateReference(string file, string value, string site, bool runtime)
{
    string reference = WebUtility.HtmlDecode(value);
    if (runtime && reference.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return;
    if (reference.StartsWith("//") || Uri.TryCreate(reference, UriKind.Absolute, out _))
    {
        if (runtime) throw new InvalidOperationException($"Nonlocal runtime resource in {file}: {reference}");
        return;
    }
    string relative = Uri.UnescapeDataString(reference.Split('?', '#')[0]);
    string target = relative.Length == 0 ? file : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, relative));
    if (!Path.GetRelativePath(site, target).StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
    {
        if (Directory.Exists(target)) throw new InvalidOperationException($"Directory reference in {file}: {reference} -> {target}");
        RequireFile(target);
    }
    else throw new InvalidOperationException($"Reference escapes offline help in {file}: {reference}");
    if (!runtime && reference.Contains('#') && Path.GetExtension(target) == ".html")
    {
        string fragment = Uri.UnescapeDataString(reference[(reference.IndexOf('#') + 1)..]);
        if (fragment.Length != 0 && !Regex.Matches(File.ReadAllText(target), "\\bid=[\"']([^\"']*)[\"']")
            .Any(id => WebUtility.HtmlDecode(id.Groups[1].Value) == fragment))
            throw new InvalidOperationException($"Missing fragment in {file}: {reference}");
    }
}
static void ValidateMath(string content, string file)
{
    foreach (Match math in Regex.Matches(content, "<math\\b.*?</math>", RegexOptions.Singleline))
    {
        var element = XElement.Parse(math.Value);
        if (element.Name != XName.Get("math", "http://www.w3.org/1998/Math/MathML")
            || string.IsNullOrWhiteSpace((string?)element.Attribute("aria-label")))
            throw new InvalidOperationException($"Invalid or inaccessible MathML in {file}");
    }
    if (Regex.Matches(content, "<math\\b").Count != Regex.Matches(content, "</math>").Count)
        throw new InvalidOperationException($"Unclosed MathML in {file}");
}
static void CopyTree(string source, string destination)
{
    foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        string target = Path.Combine(destination, Path.GetRelativePath(source, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }
}
static string ScriptDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
static string ResolveZensical(string help)
{
    string executable = OperatingSystem.IsWindows() ? "zensical.exe" : "zensical";
    string local = Path.Combine(help, ".venv", OperatingSystem.IsWindows() ? "Scripts" : "bin", executable);
    if (File.Exists(local)) return local;
    foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
    {
        if (string.IsNullOrWhiteSpace(directory)) continue;
        string candidate = Path.GetFullPath(Path.Combine(directory, executable));
        if (File.Exists(candidate)) return candidate;
    }
    throw new InvalidOperationException($"Zensical was not found at {local} or on PATH. " +
        "Install Python 3.11+ and run pip install -r help/requirements.txt in your Python environment.");
}
static void RequireFile(string path)
{
    if (!File.Exists(path) || new FileInfo(path).Length == 0) throw new InvalidOperationException($"Missing or empty help file: {path}");
}
static void RequirePngAssets(string directory, string[] names)
{
    foreach (string name in names) RequireFile(Path.Combine(directory, name + ".png"));
    foreach (string file in Directory.EnumerateFiles(directory, "*.png", SearchOption.AllDirectories))
        if (!Path.GetRelativePath(directory, file).StartsWith("screenshots" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !names.Contains(Path.GetFileNameWithoutExtension(file), StringComparer.Ordinal))
            throw new InvalidOperationException($"Unexpected help PNG: {file}");
}
static void RequireExampleAssets(string directory, string[] ids)
{
    foreach (string id in ids) RequireFile(Path.Combine(directory, id + ".spandraft"));
    foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        if (Path.GetExtension(file) != ".spandraft" || !ids.Contains(Path.GetFileNameWithoutExtension(file), StringComparer.Ordinal))
            throw new InvalidOperationException($"Unexpected help example file: {file}");
}
// The Markdown links the example file (a download on the website). Offline, the link opens the example in the running
// application through spandraft://beispiel/<id>; the file itself stays reachable for systems without the protocol handler.
static string RewriteExampleLinks(string content, string html, string output, string files, string language, string[] ids) =>
    Regex.Replace(content, "<a\\b(?<before>[^>]*?)\\bhref=[\"'](?<url>[^\"']+\\.spandraft)[\"'](?<after>[^>]*)>(?<text>.*?)</a>", match =>
    {
        string url = Uri.UnescapeDataString(WebUtility.HtmlDecode(match.Groups["url"].Value));
        string id = Path.GetFileNameWithoutExtension(url);
        string staged = Path.Combine(output, "assets", "examples", id + ".spandraft");
        if (!ids.Contains(id, StringComparer.Ordinal) || Path.GetFullPath(Path.Combine(Path.GetDirectoryName(html)!, url)) != staged)
            throw new InvalidOperationException($"Unknown help example link in {html}: {url}");
        string file = Path.GetRelativePath(Path.GetDirectoryName(html)!, Path.Combine(files, id + ".spandraft")).Replace('\\', '/');
        string link = $"<a href=\"{WebUtility.HtmlEncode(file)}\">{id}.spandraft</a>";
        string hint = language == "de"
            ? $"Öffnet sich SpanDraft nicht, laden Sie die Beispieldatei {link} herunter und öffnen Sie sie in SpanDraft über <strong>Datei › Öffnen…</strong>"
            : $"If SpanDraft does not open, download the example file {link} and open it in SpanDraft with <strong>File › Open…</strong>";
        string open = language == "de" ? "Beispiel in SpanDraft öffnen" : "Open example in SpanDraft";
        return $"<a{match.Groups["before"].Value.TrimEnd()} href=\"spandraft://beispiel/{id}\"{match.Groups["after"].Value}>{open}</a>"
            + $"<br><span class=\"spandraft-example-fallback\">{hint}</span>";
    }, RegexOptions.IgnoreCase | RegexOptions.Singleline);
// Each example is linked exactly once per language, on its page, through its route and its local file; nothing else.
static void ValidateExampleLinks(string output, string files, IReadOnlyDictionary<string, string> pages)
{
    var found = new List<(string Page, string Id)>();
    foreach (string html in Directory.GetFiles(output, "*.html", SearchOption.AllDirectories))
    {
        string page = Path.GetRelativePath(output, html).Replace('\\', '/');
        foreach (Match reference in Regex.Matches(File.ReadAllText(html), "\\bhref=[\"'](?<url>[^\"']+)[\"']", RegexOptions.IgnoreCase))
        {
            string url = WebUtility.HtmlDecode(reference.Groups["url"].Value);
            if (url.StartsWith("spandraft:", StringComparison.OrdinalIgnoreCase))
            {
                var route = Regex.Match(url, "^spandraft://beispiel/(?<id>[a-z0-9-]+)$");
                if (!route.Success || !pages.ContainsKey(route.Groups["id"].Value))
                    throw new InvalidOperationException($"Invalid example route in {html}: {url}");
                found.Add((page, route.Groups["id"].Value));
            }
            else if (url.EndsWith(".spandraft", StringComparison.OrdinalIgnoreCase))
            {
                string id = Path.GetFileNameWithoutExtension(url);
                if (!pages.TryGetValue(id, out var expected) || expected != page
                    || Path.GetFullPath(Path.Combine(Path.GetDirectoryName(html)!, Uri.UnescapeDataString(url))) != Path.Combine(files, id + ".spandraft"))
                    throw new InvalidOperationException($"Unconverted or misplaced example file link in {html}: {url}");
                RequireFile(Path.Combine(files, id + ".spandraft"));
            }
        }
    }
    var expectedLinks = pages.Select(p => (p.Value, p.Key)).Order().ToList();
    if (!found.Order().SequenceEqual(expectedLinks))
        throw new InvalidOperationException($"Example links in {output} do not match: {string.Join(", ", found)}");
}
static async Task Run(string directory, string executable, params string[] arguments)
{
    var start = new ProcessStartInfo(executable) { WorkingDirectory = directory, UseShellExecute = false };
    foreach (string argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Cannot start {executable}.");
    await process.WaitForExitAsync();
    if (process.ExitCode != 0) throw new InvalidOperationException($"{executable} failed with exit code {process.ExitCode}.");
}

sealed record HelpPages(Dictionary<string, HelpManual> Languages, Dictionary<string, Dictionary<string, string>> Targets);
sealed record HelpManual(HelpNode Home, HelpNode[] Nav);
// A page (Page and its language Partner) or a chapter (Pages).
sealed record HelpNode(string Title, string? Page, string? Partner, HelpNode[]? Pages)
{
    public IEnumerable<HelpNode> Leaves() => Pages is null ? [this] : Pages.SelectMany(page => page.Leaves());
}
