using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpanDraft.Desktop;

/// <summary>Opens the bundled offline manual through the owning Avalonia window's launcher.</summary>
public sealed class UserManualLauncher(Func<Uri, Task<bool>> launch, string? baseDirectory = null)
{
    public async Task<bool> OpenAsync(string? topic = null)
    {
        try
        {
            string directory = Path.GetFullPath(Path.Combine(baseDirectory ?? AppContext.BaseDirectory, "Help",
                CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en"));
            string path = Path.Combine(directory, "index.html");
            string? fragment = null;
            string manifest = Path.Combine(directory, "targets.json");
            if (topic is not null && File.Exists(manifest))
            {
                var targets = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(manifest));
                if (targets?.TryGetValue(topic, out string? route) == true &&
                    Regex.IsMatch(route, @"\A(?:[a-z0-9-]+/)*[a-z0-9-]+\.html#help-[a-z0-9-]+\z"))
                {
                    var parts = route.Split('#');
                    string target = Path.Combine(directory, parts[0]);
                    if (File.Exists(target))
                    {
                        path = target;
                        fragment = parts[1];
                    }
                }
            }
            return File.Exists(path) && await launch(new UriBuilder(new Uri(path)) { Fragment = fragment ?? "" }.Uri);
        }
        catch (Exception) { return false; }
    }
}
