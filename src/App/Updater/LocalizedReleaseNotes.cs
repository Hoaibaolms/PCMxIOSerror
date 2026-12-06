using System.IO;
using IPhoneMirror.App.Localization;

namespace IPhoneMirror.App.Updater;

internal static class LocalizedReleaseNotes
{
    internal static string ChangelogFileName =>
        LocalizationService.EffectiveCulture.Name == LocalizationService.TraditionalChineseTaiwan
            ? "CHANGELOG.zh-TW.md" : "CHANGELOG.md";

    internal static string? FindSection(string changelog, string tagName)
    {
        var version = tagName.StartsWith('v') ? tagName[1..] : tagName;
        var heading = "## [" + version + "]";
        using var reader = new StringReader(changelog);
        var lines = new List<string>();
        var found = false;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (found) break;
                found = line == heading || line.StartsWith(heading + " - ", StringComparison.Ordinal);
                continue;
            }
            if (found)
            {
                if (line.StartsWith('[') && line.Contains("]: ", StringComparison.Ordinal)) break;
                lines.Add(line);
            }
        }
        var body = string.Join("\n", lines).Trim();
        return found && body.Length > 0 ? body : null;
    }
}
