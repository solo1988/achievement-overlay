namespace AchievementOverlay;

/// <summary>
/// Compares the settings a dialog collected against the ones currently in config. The result drives
/// two things: only changed keys are written back, and the host reads it to decide which live
/// re-wiring a save actually needs (a games rescan, a watcher rebuild, a hotkey re-registration).
/// </summary>
internal static class SettingsDiff
{
    /// <summary>
    /// Returns the user-facing settings that differ, keyed by <see cref="SettingsData"/> property
    /// name. App-managed state — the trackingConfigured map — is never part of the comparison, so a
    /// save can't drop or resurrect a game's setup confirmation.
    /// </summary>
    public static Dictionary<string, object?> Compute(SettingsData current, SettingsData edited)
    {
        var changed = new Dictionary<string, object?>();
        AddIfChanged(changed, nameof(SettingsData.GamesPaths), current.GamesPaths ?? "", edited.GamesPaths ?? "");
        AddIfChanged(changed, nameof(SettingsData.GseSavesPaths), current.GseSavesPaths, edited.GseSavesPaths);
        AddIfChanged(changed, nameof(SettingsData.Language), current.Language, edited.Language);
        AddIfChanged(changed, nameof(SettingsData.UiLanguage), current.UiLanguage ?? "ru", edited.UiLanguage ?? "ru");
        AddIfChanged(changed, nameof(SettingsData.PanelBackdropOpacity), current.PanelBackdropOpacity, edited.PanelBackdropOpacity);
        AddIfChanged(changed, nameof(SettingsData.PanelUiScale), current.PanelUiScale, edited.PanelUiScale);
        AddIfChanged(changed, nameof(SettingsData.PanelDefaultFilter), current.PanelDefaultFilter ?? "", edited.PanelDefaultFilter ?? "");
        AddIfChanged(changed, nameof(SettingsData.PanelLastFilter), current.PanelLastFilter ?? "", edited.PanelLastFilter ?? "");
        if (!SameSequence(current.LinkTemplates, edited.LinkTemplates))
            changed[nameof(SettingsData.LinkTemplates)] = edited.LinkTemplates ?? [];
        if (!SameMap(current.UsefulGameUrls, edited.UsefulGameUrls))
            changed[nameof(SettingsData.UsefulGameUrls)] = edited.UsefulGameUrls ?? new Dictionary<string, string>();
        AddIfChanged(changed, nameof(SettingsData.Font), current.Font, edited.Font);
        AddIfChanged(changed, nameof(SettingsData.Scale), current.Scale, edited.Scale);
        AddIfChanged(changed, nameof(SettingsData.NotificationPosition), current.NotificationPosition, edited.NotificationPosition);
        AddIfChanged(changed, nameof(SettingsData.NotificationBackground), current.NotificationBackground, edited.NotificationBackground);
        AddIfChanged(changed, nameof(SettingsData.SoundEnabled), current.SoundEnabled, edited.SoundEnabled);
        AddIfChanged(changed, nameof(SettingsData.SoundPath), current.SoundPath, edited.SoundPath);
        AddIfChanged(changed, nameof(SettingsData.DisplayDuration), current.DisplayDuration, edited.DisplayDuration);
        AddIfChanged(changed, nameof(SettingsData.UseGameOverlaySettings), current.UseGameOverlaySettings, edited.UseGameOverlaySettings);
        AddIfChanged(changed, nameof(SettingsData.ShowProgressNotifications), current.ShowProgressNotifications, edited.ShowProgressNotifications);
        AddIfChanged(changed, nameof(SettingsData.RecentAchievementsShortcut), current.RecentAchievementsShortcut, edited.RecentAchievementsShortcut);
        AddIfChanged(changed, nameof(SettingsData.RecentAchievementsCount), current.RecentAchievementsCount, edited.RecentAchievementsCount);
        AddIfChanged(changed, nameof(SettingsData.GameAchievementsShortcut), current.GameAchievementsShortcut, edited.GameAchievementsShortcut);
        AddIfChanged(changed, nameof(SettingsData.AllGamesShortcut), current.AllGamesShortcut, edited.AllGamesShortcut);
        AddIfChanged(changed, nameof(SettingsData.RemoteSyncEnabled), current.RemoteSyncEnabled, edited.RemoteSyncEnabled);
        AddIfChanged(changed, nameof(SettingsData.RemoteSyncEndpoint), current.RemoteSyncEndpoint, edited.RemoteSyncEndpoint);
        AddIfChanged(changed, nameof(SettingsData.RemoteSyncUserId), current.RemoteSyncUserId, edited.RemoteSyncUserId);
        AddIfChanged(changed, nameof(SettingsData.RemoteSyncTimeOffsetHours), current.RemoteSyncTimeOffsetHours, edited.RemoteSyncTimeOffsetHours);
        AddIfChanged(changed, nameof(SettingsData.ScreenshotOnUnlock), current.ScreenshotOnUnlock, edited.ScreenshotOnUnlock);
        AddIfChanged(changed, nameof(SettingsData.ScreenshotFolder), current.ScreenshotFolder ?? "", edited.ScreenshotFolder ?? "");
        AddIfChanged(changed, nameof(SettingsData.LoadStrategeTips), current.LoadStrategeTips, edited.LoadStrategeTips);
        AddIfChanged(changed, nameof(SettingsData.UseWebViewFallback), current.UseWebViewFallback, edited.UseWebViewFallback);
        AddIfChanged(changed, nameof(SettingsData.UseJinaReaderFallback), current.UseJinaReaderFallback, edited.UseJinaReaderFallback);
        AddIfChanged(changed, nameof(SettingsData.UseGameBackground), current.UseGameBackground, edited.UseGameBackground);
        AddIfChanged(changed, nameof(SettingsData.OpenOverlayOnStartup), current.OpenOverlayOnStartup, edited.OpenOverlayOnStartup);
        if (!SameMap(current.GameExecutables, edited.GameExecutables))
            changed[nameof(SettingsData.GameExecutables)] = edited.GameExecutables ?? new Dictionary<string, string>();
        AddIfChanged(changed, nameof(SettingsData.GamepadPanelEnabled), current.GamepadPanelEnabled, edited.GamepadPanelEnabled);
        AddIfChanged(changed, nameof(SettingsData.GamepadCombo), current.GamepadCombo, edited.GamepadCombo);
        AddIfChanged(changed, nameof(SettingsData.GamepadHoldMs), current.GamepadHoldMs, edited.GamepadHoldMs);
        AddIfChanged(changed, nameof(SettingsData.PanelShortcut), current.PanelShortcut, edited.PanelShortcut);
        AddIfChanged(changed, nameof(SettingsData.PauseGameOnPanel), current.PauseGameOnPanel, edited.PauseGameOnPanel);
        AddIfChanged(changed, nameof(SettingsData.PauseExclusions), current.PauseExclusions ?? "", edited.PauseExclusions ?? "");
        if (!SameSequence(current.StrategePlatforms, edited.StrategePlatforms))
            changed[nameof(SettingsData.StrategePlatforms)] = edited.StrategePlatforms ?? [];
        if (!SameSequence(current.StrategeListTemplates, edited.StrategeListTemplates))
            changed[nameof(SettingsData.StrategeListTemplates)] = edited.StrategeListTemplates ?? [];
        if (!SameMap(current.StrategeGameUrls, edited.StrategeGameUrls))
            changed[nameof(SettingsData.StrategeGameUrls)] = edited.StrategeGameUrls ?? new Dictionary<string, string>();
        // A key absent from config and a key the user cleared are the same state, so compare both as "".
        AddIfChanged(changed, nameof(SettingsData.SteamWebApiKey), current.SteamWebApiKey ?? "", edited.SteamWebApiKey ?? "");
        AddIfChanged(changed, nameof(SettingsData.FirecrawlApiKey), current.FirecrawlApiKey ?? "", edited.FirecrawlApiKey ?? "");
        return changed;
    }

    private static bool SameSequence(IReadOnlyList<string>? current, IReadOnlyList<string>? edited)
    {
        current ??= [];
        edited ??= [];
        return current.Count == edited.Count && current.SequenceEqual(edited, StringComparer.Ordinal);
    }

    private static bool SameMap(IReadOnlyDictionary<string, string>? current, IReadOnlyDictionary<string, string>? edited)
    {
        current ??= new Dictionary<string, string>();
        edited ??= new Dictionary<string, string>();
        if (current.Count != edited.Count)
            return false;
        foreach (var pair in current)
        {
            if (!edited.TryGetValue(pair.Key, out var value) || !string.Equals(value, pair.Value, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static void AddIfChanged<T>(Dictionary<string, object?> changed, string name, T current, T edited)
    {
        if (!EqualityComparer<T>.Default.Equals(current, edited))
            changed[name] = edited;
    }
}
