using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;

namespace AchievementOverlay;

/// <summary>
/// One Steam artwork file per game, under <c>cache/&lt;appid&gt;/background.jpg</c>.
/// A miss is remembered for the rest of the session so a missing picture is not requested again.
/// </summary>
public sealed class GameBackgroundCache
{
    private readonly string _root;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, Task<string?>> _inflight = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _missing = new(StringComparer.Ordinal);

    public GameBackgroundCache(string root, HttpClient http)
    {
        _root = root;
        _http = http;
    }

    public static IReadOnlyList<string> CandidateUrls(string appId) =>
    [
        $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/library_hero.jpg",
        $"https://cdn.akamai.steamstatic.com/steam/apps/{appId}/library_hero.jpg",
        $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/page_bg_generated_v6b.jpg",
        $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg",
        $"https://cdn.akamai.steamstatic.com/steam/apps/{appId}/header.jpg"
    ];

    public string PathFor(string appId) => Path.Combine(_root, appId, "background.jpg");

    public string? Existing(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return null;
        var path = PathFor(appId);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Returns the cached path. Makes no request when <paramref name="enabled"/> is false.</summary>
    public Task<string?> EnsureAsync(string appId, bool enabled, CancellationToken cancellationToken = default)
    {
        if (!enabled || string.IsNullOrWhiteSpace(appId) || !appId.All(char.IsAsciiDigit))
            return Task.FromResult<string?>(null);

        var existing = Existing(appId);
        if (existing != null)
            return Task.FromResult<string?>(existing);
        if (_missing.ContainsKey(appId))
            return Task.FromResult<string?>(null);

        return _inflight.GetOrAdd(appId, id => DownloadAsync(id, cancellationToken));
    }

    private async Task<string?> DownloadAsync(string appId, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var url in CandidateUrls(appId))
            {
                var bytes = await TryDownload(url, cancellationToken).ConfigureAwait(false);
                if (bytes == null)
                    continue;

                var path = PathFor(appId);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temporary = path + ".tmp";
                await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, overwrite: true);
                return path;
            }

            _missing[appId] = 0;
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            Logger.Warn($"Game background {appId}: {ex.Message}");
            return null;
        }
        finally
        {
            _inflight.TryRemove(appId, out _);
        }
    }

    private async Task<byte[]?> TryDownload(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (bytes.Length == 0)
                return null;
            var type = response.Content.Headers.ContentType?.MediaType;
            if (type != null && type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                return bytes;
            return LooksLikeImage(bytes) ? bytes : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Game background {url}: {ex.Message}");
            return null;
        }
    }

    public static bool LooksLikeImage(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return true;
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return true;
        return bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P';
    }
}
