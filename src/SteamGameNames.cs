using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace AchievementOverlay;

/// <summary>
/// The Steam store's appdetails response. The <c>name</c> field is the game's official title.
/// <c>l=english</c> is requested because that title is the one Steam publishes; a Russian listing
/// often translates the description and leaves the name, or substitutes a different spelling.
/// </summary>
public static class SteamStoreNames
{
    public static string? ParseName(string json, string appId)
    {
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(appId))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty(appId.Trim(), out var entry))
                return null;
            if (!entry.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True)
                return null;
            if (!entry.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                return null;
            if (!data.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String)
                return null;

            var text = name.GetString()?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static IReadOnlyList<GameAchievementList> Apply(
        IEnumerable<GameAchievementList> games, IReadOnlyDictionary<string, string> names)
    {
        var renamed = games.Select(game =>
            names.TryGetValue(game.AppId, out var name) ? game.WithName(name) : game);
        return AchievementCatalog.SortGames(renamed);
    }
}

/// <summary>
/// Appid → official Steam title, remembered in a file next to the exe. A later open of the lists
/// does not ask Steam again, and a machine with no network keeps the names it already learned.
/// A lookup that fails is not stored, so the folder name stays in place and the next open tries again.
/// </summary>
public sealed class SteamGameNameCache : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly HttpClient? _http;
    private readonly bool _ownsClient;
    private readonly object _gate = new();
    private Dictionary<string, string> _names;

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "game-names.json");

    public SteamGameNameCache(string path, HttpMessageHandler? handler = null, bool online = true)
    {
        _path = path;
        _names = Load(path);
        if (!online)
        {
            _http = null;
            _ownsClient = false;
            return;
        }

        _http = handler == null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(8) }
            : new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
        _ownsClient = true;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AchievementOverlay");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public IReadOnlyDictionary<string, string> Snapshot()
    {
        lock (_gate)
            return new Dictionary<string, string>(_names, StringComparer.Ordinal);
    }

    public string Resolve(string appId, string fallback)
    {
        lock (_gate)
        {
            if (_names.TryGetValue(appId, out var name) && !string.IsNullOrWhiteSpace(name))
                return name;
        }

        return fallback;
    }

    /// <summary>
    /// Asks the store for every appid that is not already cached. Returns the names learned this
    /// call; an empty dictionary means nothing new (offline, or everything was already known).
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> FetchMissingAsync(
        IEnumerable<string> appIds, CancellationToken cancellationToken = default)
    {
        var missing = new List<string>();
        lock (_gate)
        {
            foreach (var appId in appIds)
            {
                if (string.IsNullOrWhiteSpace(appId) || !appId.All(char.IsAsciiDigit))
                    continue;
                if (!_names.ContainsKey(appId) && !missing.Contains(appId, StringComparer.Ordinal))
                    missing.Add(appId);
            }
        }

        var learned = new Dictionary<string, string>(StringComparer.Ordinal);
        if (missing.Count == 0 || _http == null)
            return learned;

        using var gate = new SemaphoreSlim(4);
        var tasks = missing.Select(async appId =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var name = await FetchOneAsync(appId, cancellationToken).ConfigureAwait(false);
                if (name == null)
                    return;
                lock (learned)
                    learned[appId] = name;
            }
            finally
            {
                gate.Release();
            }
        });

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Steam name lookup stopped: {ex.Message}");
        }

        if (learned.Count == 0)
            return learned;

        lock (_gate)
        {
            foreach (var (appId, name) in learned)
                _names[appId] = name;
            SaveNoLock();
        }

        foreach (var (appId, name) in learned)
            Logger.Info($"Steam name: appid={appId} name={name}");

        return learned;
    }

    public void Dispose()
    {
        if (_ownsClient)
            _http?.Dispose();
    }

    private async Task<string?> FetchOneAsync(string appId, CancellationToken cancellationToken)
    {
        if (_http == null)
            return null;

        var url = $"https://store.steampowered.com/api/appdetails?appids={Uri.EscapeDataString(appId)}&cc=us&l=english";
        try
        {
            var json = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            return SteamStoreNames.ParseName(json, appId);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Logger.Info($"Steam name lookup failed for appid={appId}: {ex.Message}");
            return null;
        }
    }

    private void SaveNoLock()
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var json = JsonSerializer.Serialize(_names, JsonOptions);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, json);
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn($"Could not save Steam game names: {ex.Message}");
        }
    }

    private static Dictionary<string, string> Load(string path)
    {
        if (!File.Exists(path))
            return new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            var json = File.ReadAllText(path);
            var read = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            return read == null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(read, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Logger.Warn($"Steam game-name cache is unreadable ({ex.Message}); starting empty.");
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}
