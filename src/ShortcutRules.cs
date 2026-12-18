namespace AchievementOverlay;

/// <summary>
/// The three list shortcuts share one RegisterHotKey table. Two of them set to the same combination
/// means the second registration fails and that list silently has no shortcut, so the settings
/// window asks before it saves.
/// </summary>
internal static class ShortcutRules
{
    public static string? Clash(string? recent, string? currentGame, string? allGames)
    {
        var entries = new (string Name, string Value)[]
        {
            ("recent achievements", (recent ?? "").Trim()),
            ("current game", (currentGame ?? "").Trim()),
            ("all games", (allGames ?? "").Trim())
        };

        for (var i = 0; i < entries.Length; i++)
        {
            if (entries[i].Value.Length == 0)
                continue;

            for (var j = i + 1; j < entries.Length; j++)
            {
                if (entries[j].Value.Length == 0)
                    continue;

                if (string.Equals(entries[i].Value, entries[j].Value, StringComparison.OrdinalIgnoreCase))
                    return UiText.T("'{shortcut}' is assigned to both {a} and {b}. Each one needs its own combination.")
                        .Replace("{shortcut}", entries[i].Value)
                        .Replace("{a}", UiText.T(entries[i].Name))
                        .Replace("{b}", UiText.T(entries[j].Name));
            }
        }

        return null;
    }
}
