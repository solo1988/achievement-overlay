using System.Diagnostics;

namespace AchievementOverlay;

/// <summary>
/// The two searches a list row offers. The query is the name on screen, which is the Steam title
/// plus the achievement's display name — the same words a person would type.
/// </summary>
public static class AchievementLinks
{
    public static string YouTube(
        string gameName,
        string achievementDisplayName,
        IEnumerable<string>? templates = null,
        IReadOnlyDictionary<string, string>? overrides = null,
        string? appId = null)
    {
        var fields = new LinkFields(gameName, appId ?? "", achievementDisplayName);
        return LinkTemplates.Resolve(templates, overrides, appId ?? "", LinkTemplates.YouTube, fields);
    }

    /// <summary>The game's guide list, with no achievement search. One button per game, not per row.</summary>
    public static string SteamGuides(
        string appId,
        IEnumerable<string>? templates = null,
        IReadOnlyDictionary<string, string>? overrides = null)
    {
        var fields = new LinkFields("", appId ?? "", "");
        return LinkTemplates.Resolve(templates, overrides, appId ?? "", LinkTemplates.SteamGuides, fields);
    }

    public static void Open(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not open '{url}': {ex.Message}");
        }
    }
}
