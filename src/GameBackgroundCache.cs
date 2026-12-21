using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;

namespace AchievementOverlay;

/// <summary>
/// Steam artwork per game, under <c>cache/&lt;appid&gt;/background.jpg</c> and <c>header.jpg</c>.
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

    public static IReadOnlyList<string> HeaderUrls(string appId) =>
    [
        $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg",
        $"https://cdn.akamai.steamstatic.com/steam/apps/{appId}/header.jpg"
    ];

    public string PathFor(string appId) => Path.Combine(_root, appId, "background.jpg");

    public string HeaderPathFor(string appId) => Path.Combine(_root, appId, "header.jpg");

    public string? Existing(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return null;
        var path = PathFor(appId);
        return File.Exists(path) ? path : null;
    }

    public string? ExistingHeader(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return null;
        var path = HeaderPathFor(appId);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Returns the cached path. Makes no request when <paramref name="enabled"/> is false.</summary>
    public Task<string?> EnsureAsync(string appId, bool enabled, CancellationToken cancellationToken = default)
        => EnsureFileAsync(appId, enabled, header: false, cancellationToken);

    /// <summary>Caches <c>header.jpg</c>. Makes no request when <paramref name="enabled"/> is false.</summary>
    public Task<string?> EnsureHeaderAsync(string appId, bool enabled, CancellationToken cancellationToken = default)
        => EnsureFileAsync(appId, enabled, header: true, cancellationToken);

    private Task<string?> EnsureFileAsync(string appId, bool enabled, bool header, CancellationToken cancellationToken)
    {
        if (!enabled || string.IsNullOrWhiteSpace(appId) || !appId.All(char.IsAsciiDigit))
            return Task.FromResult<string?>(null);

        var existing = header ? ExistingHeader(appId) : Existing(appId);
        if (existing != null)
            return Task.FromResult<string?>(existing);
        var key = (header ? "header:" : "background:") + appId;
        if (_missing.ContainsKey(key))
            return Task.FromResult<string?>(null);

        return _inflight.GetOrAdd(key, _ => DownloadAsync(appId, header, cancellationToken));
    }

    private async Task<string?> DownloadAsync(string appId, bool header, CancellationToken cancellationToken)
    {
        var key = (header ? "header:" : "background:") + appId;
        try
        {
            foreach (var url in header ? HeaderUrls(appId) : CandidateUrls(appId))
            {
                var bytes = await TryDownload(url, cancellationToken).ConfigureAwait(false);
                if (bytes == null)
                    continue;

                var path = header ? HeaderPathFor(appId) : PathFor(appId);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temporary = path + ".tmp";
                await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, overwrite: true);
                return path;
            }

            _missing[key] = 0;
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            Logger.Warn($"Game background {appId}: {ex.Message}");
            return null;
        }
        finally
        {
            _inflight.TryRemove(key, out _);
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
