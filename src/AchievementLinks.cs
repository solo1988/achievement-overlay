using System.Diagnostics;

namespace AchievementOverlay;

/// <summary>
/// The two searches a list row offers. The query is the name on screen, which is the Steam title
/// plus the achievement's display name — the same words a person would type.
/// </summary>
public static class AchievementLinks
{
    public static string YouTube(string gameName, string achievementDisplayName)
    {
        var query = $"{gameName} {achievementDisplayName} achievement";
        return "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(query);
    }

    /// <summary>The game's guide list, with no achievement search. One button per game, not per row.</summary>
    public static string SteamGuides(string appId)
        => $"https://steamcommunity.com/app/{Uri.EscapeDataString(appId ?? "")}/guides/";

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
