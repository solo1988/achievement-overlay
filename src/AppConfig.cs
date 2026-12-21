using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace AchievementOverlay;

public sealed class AppConfig
{
    private static readonly string ExeDir = AppContext.BaseDirectory;
    private static readonly string SettingsPath = Path.Combine(ExeDir, "config.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>The config file a default-constructed <see cref="AppConfig"/> reads, next to the executable.</summary>
    public static string ConfigFilePath => SettingsPath;

    private DateTime _lastWriteTimeUtc;
    private SettingsData _settings = null!;
    private readonly object _lock = new();
    private readonly string _settingsFilePath;

    public AppConfig()
    {
        _settingsFilePath = SettingsPath;
        _settings = Load();
    }

    /// <summary>
    /// Internal constructor for testing — accepts a custom settings path.
    /// </summary>
    internal AppConfig(string settingsPath)
    {
        _settingsFilePath = settingsPath;
        _settings = Load(settingsPath);
    }

    public string[] GamesPaths { get { Reload(); return _gamesPaths ??= ParseGamesPaths(_settings.GamesPaths); } }
    public string[] GseSavesPaths { get { Reload(); return _gseSavesPaths ??= ParseGamesPaths(_settings.GseSavesPaths); } }
    public string Language { get { Reload(); return _settings.Language; } }

    public string UiLanguage { get { Reload(); return string.IsNullOrWhiteSpace(_settings.UiLanguage) ? UiText.Russian : _settings.UiLanguage; } }

    public int PanelBackdropOpacity { get { Reload(); return _settings.PanelBackdropOpacity; } }

    public int PanelUiScale { get { Reload(); return _settings.PanelUiScale; } }

    public string PanelDefaultFilter { get { Reload(); return string.IsNullOrWhiteSpace(_settings.PanelDefaultFilter) ? "NotObtained" : _settings.PanelDefaultFilter; } }

    public string PanelLastFilter { get { Reload(); return _settings.PanelLastFilter ?? "NotObtained"; } }

    public IReadOnlyList<string> LinkTemplates { get { Reload(); return _settings.LinkTemplates ?? LinkTemplatesDefaults(); } }

    public IReadOnlyDictionary<string, string> UsefulGameUrls { get { Reload(); return _settings.UsefulGameUrls ?? new Dictionary<string, string>(); } }

    private static List<string> LinkTemplatesDefaults() => AchievementOverlay.LinkTemplates.DefaultLines().ToList();
    public bool SoundEnabled { get { Reload(); return _settings.SoundEnabled; } }
    public string SoundPath { get { Reload(); return _settings.SoundPath; } }
    public int DisplayDuration { get { Reload(); return _settings.DisplayDuration; } }
    public bool UseGameOverlaySettings { get { Reload(); return _settings.UseGameOverlaySettings; } }
    public bool ShowProgressNotifications { get { Reload(); return _settings.ShowProgressNotifications; } }
    public string RecentAchievementsShortcut { get { Reload(); return _settings.RecentAchievementsShortcut; } }
    public int RecentAchievementsCount { get { Reload(); return _settings.RecentAchievementsCount; } }
    public string GameAchievementsShortcut { get { Reload(); return _settings.GameAchievementsShortcut; } }
    public string AllGamesShortcut { get { Reload(); return _settings.AllGamesShortcut; } }
    public bool RemoteSyncEnabled { get { Reload(); return _settings.RemoteSyncEnabled; } }
    public string RemoteSyncEndpoint { get { Reload(); return AchievementSync.EndpointOrDefault(_settings.RemoteSyncEndpoint); } }
    public int RemoteSyncUserId { get { Reload(); return _settings.RemoteSyncUserId; } }
    public int RemoteSyncTimeOffsetHours { get { Reload(); return _settings.RemoteSyncTimeOffsetHours; } }
    public bool ScreenshotOnUnlock { get { Reload(); return _settings.ScreenshotOnUnlock; } }
    public bool LoadStrategeTips { get { Reload(); return _settings.LoadStrategeTips; } }
    public bool UseWebViewFallback { get { Reload(); return _settings.UseWebViewFallback; } }
    public bool UseJinaReaderFallback { get { Reload(); return _settings.UseJinaReaderFallback; } }
    public bool UseGameBackground { get { Reload(); return _settings.UseGameBackground; } }
    public bool OpenOverlayOnStartup { get { Reload(); return _settings.OpenOverlayOnStartup; } }
    public IReadOnlyDictionary<string, string> GameExecutables
    {
        get
        {
            Reload();
            return _settings.GameExecutables ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    public string GameExecutable(string appId)
    {
        Reload();
        return _settings.GameExecutables != null && _settings.GameExecutables.TryGetValue(appId, out var path)
            ? path
            : "";
    }

    public void SetGameExecutable(string appId, string path)
    {
        var map = CopyExecutables();
        if (string.IsNullOrWhiteSpace(appId))
            return;
        if (string.IsNullOrWhiteSpace(path))
            map.Remove(appId);
        else
            map[appId] = path.Trim();
        UpdateConfigValues(new Dictionary<string, object?> { [nameof(SettingsData.GameExecutables)] = map });
    }

    public void ClearGameExecutable(string appId) => SetGameExecutable(appId, "");

    private Dictionary<string, string> CopyExecutables()
    {
        Reload();
        return _settings.GameExecutables == null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(_settings.GameExecutables, StringComparer.Ordinal);
    }
    public bool GamepadPanelEnabled { get { Reload(); return _settings.GamepadPanelEnabled; } }
    public string GamepadCombo { get { Reload(); return string.IsNullOrWhiteSpace(_settings.GamepadCombo) ? nameof(AchievementOverlay.GamepadCombo.ViewMenu) : _settings.GamepadCombo; } }
    public int GamepadHoldMs { get { Reload(); return _settings.GamepadHoldMs; } }
    public string PanelShortcut { get { Reload(); return _settings.PanelShortcut ?? ""; } }
    public bool PauseGameOnPanel { get { Reload(); return _settings.PauseGameOnPanel; } }
    public string PauseExclusions { get { Reload(); return _settings.PauseExclusions ?? ""; } }

    /// <summary>
    /// Where unlock screenshots are written. An empty setting is the Screenshots folder next to the exe.
    /// </summary>
    public string ScreenshotDirectory
    {
        get
        {
            Reload();
            var folder = _settings.ScreenshotFolder;
            if (string.IsNullOrWhiteSpace(folder))
                return Path.Combine(ExeDir, "Screenshots");
            return ExpandEnvironmentVariables(folder.Trim());
        }
    }
    public string? SteamWebApiKey { get { Reload(); return _settings.SteamWebApiKey; } }
    public string? FirecrawlApiKey { get { Reload(); return _settings.FirecrawlApiKey; } }

    private string[]? _gseSavesPaths;
    private string[]? _gamesPaths;

    public SettingsData GetCurrent()
    {
        Reload();
        return _settings;
    }

    public void UpdateConfigValue(string propertyName, object value)
    {
        UpdateConfigValue(propertyName, value, _settingsFilePath);
    }

    internal void UpdateConfigValue(string propertyName, object value, string settingsPath)
    {
        UpdateConfigValues(new Dictionary<string, object?> { [propertyName] = value }, settingsPath);
    }

    /// <summary>
    /// Writes several settings in one read-modify-write pass, keyed by <see cref="SettingsData"/>
    /// property name. The settings dialog saves through here so a save is one file write rather than
    /// one per field — every write bumps the file's timestamp and triggers a reload.
    /// </summary>
    public void UpdateConfigValues(IReadOnlyDictionary<string, object?> values)
    {
        UpdateConfigValues(values, _settingsFilePath);
    }

    public string StrategeGameUrl(string appId)
    {
        Reload();
        return _settings.StrategeGameUrls != null && _settings.StrategeGameUrls.TryGetValue(appId, out var url)
            ? url
            : "";
    }

    public void SetStrategeGameUrl(string appId, string url)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (_settings.StrategeGameUrls != null)
        {
            foreach (var pair in _settings.StrategeGameUrls)
                map[pair.Key] = pair.Value;
        }

        if (string.IsNullOrWhiteSpace(url))
            map.Remove(appId);
        else
            map[appId] = url.Trim();

        UpdateConfigValues(new Dictionary<string, object?> { [nameof(SettingsData.StrategeGameUrls)] = map });
    }

    /// <summary>Pins one Useful source for one game. The key is <c>appid|source</c>.</summary>
    public void SetUsefulGameUrl(string appId, string source, string url)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in UsefulGameUrls)
            map[pair.Key] = pair.Value;

        var key = global::AchievementOverlay.LinkTemplates.OverrideKey(appId, source);
        var normalized = global::AchievementOverlay.LinkTemplates.NormalizeUrl(url);
        if (normalized.Length == 0)
            map.Remove(key);
        else
            map[key] = normalized;

        UpdateConfigValues(new Dictionary<string, object?> { [nameof(SettingsData.UsefulGameUrls)] = map });
    }

    internal void UpdateConfigValues(IReadOnlyDictionary<string, object?> values, string settingsPath)
    {
        lock (_lock)
        {
            var names = string.Join(", ", values.Keys);
            string json;
            try
            {
                if (!File.Exists(settingsPath))
                {
                    Logger.Warn($"Config file not found, cannot update '{names}'");
                    return;
                }
                json = File.ReadAllText(settingsPath);
            }
            catch (IOException ex)
            {
                Logger.Warn($"Could not read config to update '{names}': {ex.Message}");
                return;
            }

            Dictionary<string, JsonElement> dict;
            try
            {
                dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions)
                       ?? new Dictionary<string, JsonElement>();
            }
            catch (JsonException ex)
            {
                Logger.Warn($"Config file is malformed, could not update '{names}': {ex.Message}");
                return;
            }

            foreach (var (propertyName, value) in values)
            {
                var camelKey = JsonNamingPolicy.CamelCase.ConvertName(propertyName);
                dict[camelKey] = JsonSerializer.SerializeToElement(value, JsonOptions);
            }

            var updated = JsonSerializer.Serialize(dict, JsonOptions);
            try
            {
                File.WriteAllText(settingsPath, updated);
                _lastWriteTimeUtc = File.GetLastWriteTimeUtc(settingsPath);
            }
            catch (IOException ex)
            {
                Logger.Warn($"Could not write config for '{names}': {ex.Message}");
            }
            _settings = Deserialize(updated);
            InvalidateCaches();
        }
    }

    private SettingsData Load(string? path = null)
    {
        var filePath = path ?? SettingsPath;
        if (File.Exists(filePath))
        {
            var writeTime = File.GetLastWriteTimeUtc(filePath);
            var json = File.ReadAllText(filePath);
            var result = Deserialize(json);
            _lastWriteTimeUtc = writeTime;
            return result;
        }

        throw new FileNotFoundException($"Config file not found: '{filePath}'. The file should be in the same directory as the executable.");
    }

    private void Reload(string? path = null)
    {
        var filePath = path ?? _settingsFilePath;
        if (!File.Exists(filePath))
            return;

        var currentWriteTime = File.GetLastWriteTimeUtc(filePath);
        if (currentWriteTime <= _lastWriteTimeUtc)
            return;

        lock (_lock)
        {
            // Double-check after acquiring lock
            currentWriteTime = File.GetLastWriteTimeUtc(filePath);
            if (currentWriteTime <= _lastWriteTimeUtc)
                return;

            try
            {
                var json = File.ReadAllText(filePath);
                _settings = Deserialize(json);
                _lastWriteTimeUtc = currentWriteTime;
                InvalidateCaches();
            }
            catch (JsonException)
            {
                // Malformed JSON (e.g. partially-written file) — keep last good config
                // Don't advance _lastWriteTimeUtc so the file will be re-read on next access
            }
            catch (IOException)
            {
                // File locked or inaccessible — keep last good config
                // Don't advance _lastWriteTimeUtc so the file will be re-read on next access
            }
            catch (InvalidOperationException)
            {
                // Failed validation (e.g. a required setting momentarily deleted while the user
                // edits the file) — keep last good config. Without this the exception escapes
                // every config property getter and takes the app down mid-session.
                // Don't advance _lastWriteTimeUtc so the file will be re-read on next access
            }
        }
    }

    private void InvalidateCaches()
    {
        _gseSavesPaths = null;
        _gamesPaths = null;
    }

    private static SettingsData Deserialize(string json)
    {
        var result = JsonSerializer.Deserialize<SettingsData>(json, JsonOptions) ?? new SettingsData();
        ApplyAbsentDefaults(result, json);
        Validate(result);
        return result;
    }

    /// <summary>
    /// Fills settings an older config simply does not contain. Key presence is what distinguishes
    /// "the user cleared this" from "this install has never seen this setting": a shortcut left
    /// blank stays blank, while a missing offset is the three hours the previous listener added.
    /// </summary>
    private static void ApplyAbsentDefaults(SettingsData settings, string json)
    {
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return;
        }

        if (root.ValueKind != JsonValueKind.Object)
            return;

        if (!root.TryGetProperty("gameAchievementsShortcut", out _))
            settings.GameAchievementsShortcut = AppDefaults.GameAchievementsShortcut;
        settings.GameAchievementsShortcut ??= "";

        if (!root.TryGetProperty("allGamesShortcut", out _))
            settings.AllGamesShortcut = AppDefaults.AllGamesShortcut;
        settings.AllGamesShortcut ??= "";

        settings.RemoteSyncEndpoint = settings.RemoteSyncEndpoint?.Trim() ?? "";
        if (!root.TryGetProperty("remoteSyncEndpoint", out _) || settings.RemoteSyncEndpoint.Length == 0)
            settings.RemoteSyncEndpoint = AppDefaults.RemoteSyncEndpoint;

        if (!root.TryGetProperty("remoteSyncTimeOffsetHours", out _))
            settings.RemoteSyncTimeOffsetHours = AppDefaults.RemoteSyncOffsetHours;

        // Absent means on. A key that is present and false is the user turning screenshots off.
        if (!root.TryGetProperty("screenshotOnUnlock", out _))
            settings.ScreenshotOnUnlock = true;

        if (!root.TryGetProperty("loadStrategeTips", out _))
            settings.LoadStrategeTips = true;
        if (!root.TryGetProperty("useWebViewFallback", out _))
            settings.UseWebViewFallback = true;
        if (!root.TryGetProperty("useJinaReaderFallback", out _))
            settings.UseJinaReaderFallback = true;
        if (!root.TryGetProperty("useGameBackground", out _))
            settings.UseGameBackground = false;
        if (!root.TryGetProperty("openOverlayOnStartup", out _))
            settings.OpenOverlayOnStartup = true;
        if (!root.TryGetProperty("gameExecutables", out _))
            settings.GameExecutables = new Dictionary<string, string>(StringComparer.Ordinal);
        settings.GameExecutables ??= new Dictionary<string, string>(StringComparer.Ordinal);

        if (!root.TryGetProperty("gamepadPanelEnabled", out _))
            settings.GamepadPanelEnabled = true;
        if (!root.TryGetProperty("gamepadCombo", out _) || string.IsNullOrWhiteSpace(settings.GamepadCombo))
            settings.GamepadCombo = nameof(AchievementOverlay.GamepadCombo.ViewMenu);
        if (!root.TryGetProperty("gamepadHoldMs", out _))
            settings.GamepadHoldMs = 500;
        if (!root.TryGetProperty("panelShortcut", out _))
            settings.PanelShortcut = "Ctrl+Shift+O";
        settings.PanelShortcut ??= "";
        if (!root.TryGetProperty("pauseGameOnPanel", out _))
            settings.PauseGameOnPanel = true;
        if (!root.TryGetProperty("pauseExclusions", out _))
            settings.PauseExclusions = "";
        settings.PauseExclusions ??= "";

        if (!root.TryGetProperty("strategePlatforms", out _))
            settings.StrategePlatforms = StrategeSources.DefaultPlatforms.ToList();
        settings.StrategePlatforms ??= [];

        if (!root.TryGetProperty("strategeListTemplates", out _))
            settings.StrategeListTemplates = StrategeSources.DefaultTemplates.ToList();
        settings.StrategeListTemplates ??= [];

        if (!root.TryGetProperty("strategeGameUrls", out _))
            settings.StrategeGameUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        settings.StrategeGameUrls ??= new Dictionary<string, string>(StringComparer.Ordinal);

        if (!root.TryGetProperty("uiLanguage", out _) || string.IsNullOrWhiteSpace(settings.UiLanguage))
            settings.UiLanguage = "ru";
        if (!root.TryGetProperty("panelBackdropOpacity", out _) || settings.PanelBackdropOpacity == 0)
            settings.PanelBackdropOpacity = 76;
        settings.PanelBackdropOpacity = Math.Clamp(settings.PanelBackdropOpacity, 40, 95);
        if (!root.TryGetProperty("panelUiScale", out _) || settings.PanelUiScale == 0)
            settings.PanelUiScale = 100;
        settings.PanelUiScale = Math.Clamp(settings.PanelUiScale, 85, 130);
        if (!root.TryGetProperty("panelDefaultFilter", out _) || string.IsNullOrWhiteSpace(settings.PanelDefaultFilter))
            settings.PanelDefaultFilter = "NotObtained";
        settings.PanelLastFilter ??= "NotObtained";
        if (!root.TryGetProperty("linkTemplates", out _) || settings.LinkTemplates == null || settings.LinkTemplates.Count == 0)
            settings.LinkTemplates = global::AchievementOverlay.LinkTemplates.DefaultLines().ToList();
        if (!root.TryGetProperty("usefulGameUrls", out _))
            settings.UsefulGameUrls = new Dictionary<string, string>(StringComparer.Ordinal);
        settings.UsefulGameUrls ??= new Dictionary<string, string>(StringComparer.Ordinal);
    }

    private static void Validate(SettingsData settings)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(settings.GseSavesPaths))
            errors.Add("'gseSavesPaths' is missing or empty");
        // Absent, not empty: a user with only self-describing games has no Steam game roots and
        // must not be forced to invent one. A missing key still errors, so a typo is still loud.
        if (settings.GamesPaths == null) errors.Add("'gamesPaths' is missing");
        if (settings.DisplayDuration <= 0) errors.Add("'displayDuration' is missing or invalid");
        if (settings.RecentAchievementsCount <= 0) errors.Add("'recentAchievementsCount' is missing or invalid");
        if (errors.Count > 0)
            throw new InvalidOperationException("Invalid config: " + string.Join("\n", errors));
    }

    public static string ExpandEnvironmentVariables(string path)
    {
        if (string.IsNullOrEmpty(path))
            return path;
        return Environment.ExpandEnvironmentVariables(path);
    }

    /// <summary>
    /// Folder variables an absolute path is packed back into, tried by expansion length so a nested
    /// one (%localappdata%) wins over the parent it sits under (%userprofile%).
    /// </summary>
    private static readonly string[] CollapsibleVariables =
    {
        "%appdata%", "%localappdata%", "%programdata%", "%programfiles(x86)%", "%programfiles%", "%public%", "%userprofile%"
    };

    /// <summary>
    /// The inverse of <see cref="ExpandEnvironmentVariables"/>: rewrites an absolute path back into
    /// variable form when it sits under a known folder, leaving anything else untouched. The folder
    /// picker only ever hands back absolute paths, so without this, picking the GSE Saves folder
    /// would replace the portable default '%appdata%\GSE Saves' with one machine's user profile —
    /// and a config that travels between machines would stop resolving on the other one.
    /// </summary>
    public static string CollapseEnvironmentVariables(string path)
    {
        if (string.IsNullOrEmpty(path))
            return path;

        string? bestVariable = null;
        var bestLength = 0;

        foreach (var variable in CollapsibleVariables)
        {
            // An undefined variable expands to itself, which is never a path prefix worth using.
            var expanded = ExpandEnvironmentVariables(variable);
            if (expanded == variable || string.IsNullOrEmpty(expanded))
                continue;

            expanded = Path.TrimEndingDirectorySeparator(expanded);
            if (expanded.Length > bestLength && StartsWithFolder(path, expanded))
            {
                bestVariable = variable;
                bestLength = expanded.Length;
            }
        }

        return bestVariable == null ? path : bestVariable + path[bestLength..];
    }

    /// <summary>
    /// The same substitution applied to every known folder <em>inside</em> a longer string, for text
    /// that is not itself a path — a log line, a message quoting a file. A diagnostic report runs its
    /// log through this so the Windows account name stops riding along inside
    /// <c>C:\Users\Sam\AppData\Roaming\GSE Saves</c>, which is a fact about the person rather than
    /// about the problem. Longest expansion first, so <c>%appdata%</c> claims a path before
    /// <c>%userprofile%</c> can take the front of it.
    /// </summary>
    public static string CollapseEnvironmentVariablesInText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var byDepth = CollapsibleVariables
            .Select(variable => (Variable: variable, Expanded: Path.TrimEndingDirectorySeparator(ExpandEnvironmentVariables(variable))))
            .Where(pair => pair.Expanded != pair.Variable && !string.IsNullOrEmpty(pair.Expanded))
            .OrderByDescending(pair => pair.Expanded.Length);

        foreach (var (variable, expanded) in byDepth)
        {
            text = text.Replace(expanded, variable, StringComparison.OrdinalIgnoreCase);
            // Also the forward-slash spelling: Windows accepts it, so a hand-edited config or a
            // third-party file can carry 'C:/Users/Sam/...' where nothing this app writes would.
            text = text.Replace(expanded.Replace('\\', '/'), variable, StringComparison.OrdinalIgnoreCase);
        }

        return text;
    }

    /// <summary>
    /// True when <paramref name="path"/> is <paramref name="folder"/> or sits inside it. The
    /// separator check is what stops 'C:\Users\Bobby' from matching the folder 'C:\Users\Bob'.
    /// </summary>
    private static bool StartsWithFolder(string path, string folder)
    {
        if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
            return false;

        return path.Length == folder.Length || path[folder.Length] is '\\' or '/';
    }

    /// <summary>
    /// Splits a semicolon-separated setting <em>without</em> expanding environment variables. The
    /// settings dialog round-trips entries straight back into config, so '%appdata%\GSE Saves' has
    /// to stay written that way rather than being frozen to one machine's absolute path.
    /// </summary>
    public static string[] SplitRawPaths(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? Array.Empty<string>()
            : value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// The same list, expanded and ready to use. Splits through <see cref="SplitRawPaths"/> so the
    /// ';' convention is stated once — the raw and expanded readings can't disagree about it.
    /// </summary>
    public static string[] ParseGamesPaths(string? gamesPaths) =>
        SplitRawPaths(gamesPaths)
            .Select(ExpandEnvironmentVariables)
            .Where(p => !string.IsNullOrEmpty(p))
            .ToArray();

    private static string ExpandAndCache(ref string? cached, string raw)
    {
        return cached ??= ExpandEnvironmentVariables(raw);
    }

    // --- Registry auto-start ---

    private const string RegistryRunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "AchievementOverlay";

    public static bool IsStartWithWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RegistryRunKey, false);
        return key?.GetValue(AppName) != null;
    }

    public static void SetStartWithWindows(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RegistryRunKey, true);
        if (key == null) return;

        if (enabled)
        {
            var exePath = Environment.ProcessPath;
            if (exePath != null)
                key.SetValue(AppName, $"\"{exePath}\"");
        }
        else
        {
            key.DeleteValue(AppName, false);
        }
    }
}

/// <summary>
/// Settings model. Defaults come from the embedded config/default.json resource —
/// do not add default values to properties here.
/// </summary>
public sealed class SettingsData
{
    /// <summary>
    /// Null means the key is absent (a config error); an empty string is a valid choice for a user
    /// whose games all describe their own achievements in the unlock file.
    /// </summary>
    [JsonPropertyName("gamesPaths")]
    public string? GamesPaths { get; set; }

    [JsonPropertyName("gseSavesPaths")]
    public string GseSavesPaths { get; set; } = "";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "";

    /// <summary>App chrome. <c>ru</c> or <c>en</c>. Separate from <see cref="Language"/>, which is achievement text.</summary>
    [JsonPropertyName("uiLanguage")]
    public string UiLanguage { get; set; } = "ru";

    [JsonPropertyName("panelBackdropOpacity")]
    public int PanelBackdropOpacity { get; set; } = 76;

    [JsonPropertyName("panelUiScale")]
    public int PanelUiScale { get; set; } = 100;

    /// <summary>NotObtained, Obtained, All, or Remember.</summary>
    [JsonPropertyName("panelDefaultFilter")]
    public string PanelDefaultFilter { get; set; } = "NotObtained";

    [JsonPropertyName("panelLastFilter")]
    public string PanelLastFilter { get; set; } = "NotObtained";

    [JsonPropertyName("linkTemplates")]
    public List<string>? LinkTemplates { get; set; }

    [JsonPropertyName("usefulGameUrls")]
    public Dictionary<string, string>? UsefulGameUrls { get; set; }

    /// <summary>
    /// Font family for the popup's text. Empty means the built-in default — resolved at render
    /// time rather than here, so a family that is later uninstalled degrades to the default
    /// instead of blanking the notification.
    /// </summary>
    [JsonPropertyName("font")]
    public string Font { get; set; } = "";

    /// <summary>Absent reads as the default share of the screen. The converter is on the type.</summary>
    [JsonPropertyName("scale")]
    public NotificationScale Scale { get; set; }

    /// <summary>
    /// Which corner or edge popups appear at. Absent reads as bottom-right — the enum's member 0 —
    /// so an existing install keeps the only position the app has ever had. The converter is on the
    /// type; the name has to camel-case to the JSON key, because that is how
    /// <see cref="AppConfig.UpdateConfigValues"/> derives it when the settings window saves.
    /// </summary>
    [JsonPropertyName("notificationPosition")]
    public NotificationAnchor NotificationPosition { get; set; }

    /// <summary>
    /// The colour behind the popup's text, alpha included. Absent, or unreadable, is the shipped
    /// <c>#DD1A1A2E</c>. The text colours are derived from it rather than configured beside it.
    /// </summary>
    [JsonPropertyName("notificationBackground")]
    public PopupBackground NotificationBackground { get; set; } = PopupBackground.Default;

    [JsonPropertyName("soundEnabled")]
    public bool SoundEnabled { get; set; }

    [JsonPropertyName("soundPath")]
    public string SoundPath { get; set; } = "";

    [JsonPropertyName("displayDuration")]
    public int DisplayDuration { get; set; }

    /// <summary>
    /// Whether a game's own <c>steam_settings/</c> may override the unlock sound, the display
    /// duration and the font for that game's popups. Absent reads as off, so an existing install
    /// never changes behaviour because of an ini someone wrote years ago and forgot; a fresh config
    /// ships with it on.
    /// </summary>
    [JsonPropertyName("useGameOverlaySettings")]
    public bool UseGameOverlaySettings { get; set; }

    /// <summary>
    /// Whether to show a popup when progress on an unearned stat-based achievement increases.
    /// Absent reads as off, so an existing install keeps unlock-only behaviour until the user opts in;
    /// a fresh config ships with it on.
    /// </summary>
    [JsonPropertyName("showProgressNotifications")]
    public bool ShowProgressNotifications { get; set; }

    [JsonPropertyName("recentAchievementsShortcut")]
    public string RecentAchievementsShortcut { get; set; } = "";

    [JsonPropertyName("recentAchievementsCount")]
    public int RecentAchievementsCount { get; set; }

    /// <summary>
    /// Shortcut for the current-game achievement list. Empty means the tray menu is the only way
    /// in. Absent — a config from before the list existed — reads as <see cref="AppDefaults.GameAchievementsShortcut"/>.
    /// </summary>
    [JsonPropertyName("gameAchievementsShortcut")]
    public string GameAchievementsShortcut { get; set; } = AppDefaults.GameAchievementsShortcut;

    /// <summary>Shortcut for the all-games window. Same absent-versus-empty rule as the current-game one.</summary>
    [JsonPropertyName("allGamesShortcut")]
    public string AllGamesShortcut { get; set; } = AppDefaults.AllGamesShortcut;

    /// <summary>
    /// Whether a new unlock is posted to <see cref="RemoteSyncEndpoint"/>. Absent reads as off, so
    /// an existing install does not start sending achievement data anywhere until the user opts in.
    /// </summary>
    [JsonPropertyName("remoteSyncEnabled")]
    public bool RemoteSyncEnabled { get; set; }

    [JsonPropertyName("remoteSyncEndpoint")]
    public string RemoteSyncEndpoint { get; set; } = AppDefaults.RemoteSyncEndpoint;

    [JsonPropertyName("remoteSyncUserId")]
    public int RemoteSyncUserId { get; set; }

    /// <summary>
    /// Hours added to the unlock file's earned_time before it is sent. Absent reads as 3, which is
    /// what the previous listener added. An explicit 0 sends the time unchanged.
    /// </summary>
    [JsonPropertyName("remoteSyncTimeOffsetHours")]
    public int RemoteSyncTimeOffsetHours { get; set; } = AppDefaults.RemoteSyncOffsetHours;

    /// <summary>
    /// Whether a full unlock saves a PNG of the monitor the game is on. Absent reads as on.
    /// Progress updates never save one, whether this is on or not.
    /// </summary>
    [JsonPropertyName("screenshotOnUnlock")]
    public bool ScreenshotOnUnlock { get; set; }

    /// <summary>Empty means the Screenshots folder next to the executable.</summary>
    [JsonPropertyName("screenshotFolder")]
    public string ScreenshotFolder { get; set; } = "";

    /// <summary>
    /// Whether opening a game list asks stratege.ru for how-to-get tips. Absent reads as on.
    /// </summary>
    [JsonPropertyName("loadStrategeTips")]
    public bool LoadStrategeTips { get; set; }

    /// <summary>Absent reads as on. A hidden WebView2 is used when a site answers with a JS challenge.</summary>
    [JsonPropertyName("useWebViewFallback")]
    public bool UseWebViewFallback { get; set; } = true;

    /// <summary>Absent reads as on. r.jina.ai is tried when WebView2 does not return the page.</summary>
    [JsonPropertyName("useJinaReaderFallback")]
    public bool UseJinaReaderFallback { get; set; } = true;

    /// <summary>Absent reads as off. Steam artwork is fetched only when this is on.</summary>
    [JsonPropertyName("useGameBackground")]
    public bool UseGameBackground { get; set; }

    /// <summary>Absent reads as on. The overlay opens itself shortly after the tray starts.</summary>
    [JsonPropertyName("openOverlayOnStartup")]
    public bool OpenOverlayOnStartup { get; set; } = true;

    /// <summary>Appid to a game executable. A path that still exists wins over auto-detection.</summary>
    [JsonPropertyName("gameExecutables")]
    public Dictionary<string, string>? GameExecutables { get; set; }

    [JsonPropertyName("gamepadPanelEnabled")]
    public bool GamepadPanelEnabled { get; set; }

    [JsonPropertyName("gamepadCombo")]
    public string GamepadCombo { get; set; } = "";

    [JsonPropertyName("gamepadHoldMs")]
    public int GamepadHoldMs { get; set; }

    [JsonPropertyName("panelShortcut")]
    public string PanelShortcut { get; set; } = "";

    [JsonPropertyName("pauseGameOnPanel")]
    public bool PauseGameOnPanel { get; set; }

    /// <summary>Exe names, separated by semicolons, that the panel must not suspend.</summary>
    [JsonPropertyName("pauseExclusions")]
    public string PauseExclusions { get; set; } = "";

    /// <summary>Platforms tried, in order, when a game has no pasted list address. Absent reads as the shipped order, which includes <c>w10</c>.</summary>
    [JsonPropertyName("strategePlatforms")]
    public List<string>? StrategePlatforms { get; set; }

    /// <summary>
    /// Addresses tried for each platform. <c>{trophy}</c> marks the tip page used when the list did
    /// not name the achievement. Absent reads as the addresses the app already requested.
    /// </summary>
    [JsonPropertyName("strategeListTemplates")]
    public List<string>? StrategeListTemplates { get; set; }

    /// <summary>AppId to an exact stratege list address. Tried before the templates.</summary>
    [JsonPropertyName("strategeGameUrls")]
    public Dictionary<string, string>? StrategeGameUrls { get; set; }

    // --- Config generator settings (optional; used by the Add-game dialog) ---

    [JsonPropertyName("steamWebApiKey")]
    public string? SteamWebApiKey { get; set; }

    [JsonPropertyName("firecrawlApiKey")]
    public string? FirecrawlApiKey { get; set; }

    // --- App-managed state (not user-facing) ---

    /// <summary>
    /// Maps appid → unix time (seconds) when the synthetic "Achievement tracking configured"
    /// notification first fired for that game. Presence means it has been shown (so it never
    /// fires again); the value is used to timestamp the Recent-achievements entry. Updated at runtime.
    /// </summary>
    [JsonPropertyName("trackingConfigured")]
    public Dictionary<string, long>? TrackingConfigured { get; set; }
}
