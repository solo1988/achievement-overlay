namespace AchievementOverlay;

/// <summary>
/// Defaults for settings an older config.json simply does not have. A key that is present, even as
/// an empty string, is the user's choice and is left alone — Backspace on a shortcut clears it on
/// purpose. The time offset is the other way around: absent means three hours, and an explicit 0
/// means send the unlock time unchanged.
/// </summary>
public static class AppDefaults
{
    public const string GameAchievementsShortcut = "Ctrl+Shift+J";

    public const string AllGamesShortcut = "Ctrl+Shift+G";

    public const string RemoteSyncEndpoint = "https://achievs.fayya.keenetic.link/api/update_achievement";

    public const int RemoteSyncOffsetHours = 3;
}
