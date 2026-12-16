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

    public static string SteamGuides(string appId, string achievementDisplayName)
    {
        var id = Uri.EscapeDataString(appId ?? "");
        return $"https://steamcommunity.com/app/{id}/guides/?searchText="
            + Uri.EscapeDataString(achievementDisplayName ?? "");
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
