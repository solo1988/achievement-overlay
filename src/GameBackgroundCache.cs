using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using SkiaSharp;

namespace AchievementOverlay;

/// <summary>
/// Steam artwork per game, under <c>cache/&lt;appid&gt;/background.jpg</c> and <c>header.jpg</c>.
/// Newer store assets live under hashed paths, so the Steam appdetails listing is consulted
/// before the unhashed CDN guesses. A miss is remembered for the rest of the session.
/// Downloads are not tied to overlay selection: a cancelled waiter still lets the file land.
/// </summary>
public sealed class GameBackgroundCache
{
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(8);

    private readonly string _root;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, Task<string?>> _inflight = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _missing = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Task<StoreArt>> _details = new(StringComparer.Ordinal);

    public GameBackgroundCache(string root, HttpClient http)
    {
        _root = root;
        _http = http;
    }

    public static string AppDetailsUrl(string appId) =>
        $"https://store.steampowered.com/api/appdetails?appids={appId}&cc=us&l=english";

    public static IReadOnlyList<string> CandidateUrls(string appId) =>
        BackgroundCandidates(appId, StoreArt.Empty);

    public static IReadOnlyList<string> HeaderUrls(string appId) =>
        HeaderCandidates(appId, StoreArt.Empty);

    public static IReadOnlyList<string> HeaderCandidates(string appId, StoreArt art)
    {
        var urls = new List<string>();
        AddMirrors(urls, art.HeaderImage);
        AddMirrors(urls, art.CapsuleImage);
        urls.Add($"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg");
        return urls;
    }

    public static IReadOnlyList<string> BackgroundCandidates(string appId, StoreArt art)
    {
        var urls = new List<string>
        {
            $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/library_hero.jpg"
        };
        AddMirrors(urls, art.BackgroundRaw);
        AddMirrors(urls, art.Background);
        AddMirrors(urls, art.HeaderImage);
        urls.Add($"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/page_bg_generated_v6b.jpg");
        urls.Add($"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg");
        return urls;
    }

    public static string? FastlyMirror(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return null;
        if (!uri.Host.Equals("shared.akamai.steamstatic.com", StringComparison.OrdinalIgnoreCase))
            return null;
        var builder = new UriBuilder(uri) { Host = "shared.fastly.steamstatic.com" };
        return builder.Uri.AbsoluteUri;
    }

    public string PathFor(string appId) => Path.Combine(_root, appId, "background.jpg");

    public string HeaderPathFor(string appId) => Path.Combine(_root, appId, "header.jpg");

    public string? Existing(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return null;
        var path = PathFor(appId);
        return Ready(path);
    }

    public string? ExistingHeader(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return null;
        var path = HeaderPathFor(appId);
        return Ready(path);
    }

    private static string? Ready(string path)
    {
        if (!File.Exists(path))
            return null;
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (IsWebp(bytes, null))
            {
                var jpeg = ForBitmapImage(bytes, "image/webp");
                if (jpeg == null)
                {
                    File.Delete(path);
                    return null;
                }

                File.WriteAllBytes(path, jpeg);
                bytes = jpeg;
            }

            if (IsJpegOrPng(bytes))
                return path;

            File.Delete(path);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn($"Game artwork cache {path}: {ex.Message}");
            return path;
        }
    }

    /// <summary>Returns the cached path. Makes no request when <paramref name="enabled"/> is false.</summary>
    public Task<string?> EnsureAsync(string appId, bool enabled, CancellationToken cancellationToken = default)
        => EnsureFileAsync(appId, enabled, header: false, cancellationToken);

    /// <summary>Caches <c>header.jpg</c>. Makes no request when <paramref name="enabled"/> is false.</summary>
    public Task<string?> EnsureHeaderAsync(string appId, bool enabled, CancellationToken cancellationToken = default)
        => EnsureFileAsync(appId, enabled, header: true, cancellationToken);

    private async Task<string?> EnsureFileAsync(string appId, bool enabled, bool header, CancellationToken cancellationToken)
    {
        if (!enabled || string.IsNullOrWhiteSpace(appId) || !appId.All(char.IsAsciiDigit))
            return null;

        var existing = header ? ExistingHeader(appId) : Existing(appId);
        if (existing != null)
            return existing;
        var key = (header ? "header:" : "background:") + appId;
        if (_missing.ContainsKey(key))
            return null;

        var download = _inflight.GetOrAdd(key, _ => DownloadAsync(appId, header));
        try
        {
            return await download.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!download.IsCompleted)
        {
            return null;
        }
    }

    private async Task<string?> DownloadAsync(string appId, bool header)
    {
        var key = (header ? "header:" : "background:") + appId;
        try
        {
            var art = await DetailsAsync(appId).ConfigureAwait(false);
            foreach (var url in header ? HeaderCandidates(appId, art) : BackgroundCandidates(appId, art))
            {
                var bytes = await TryDownload(url).ConfigureAwait(false);
                if (bytes == null)
                    continue;

                var path = header ? HeaderPathFor(appId) : PathFor(appId);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temporary = path + ".tmp";
                await File.WriteAllBytesAsync(temporary, bytes).ConfigureAwait(false);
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

    private Task<StoreArt> DetailsAsync(string appId) =>
        _details.GetOrAdd(appId, FetchDetailsAsync);

    private async Task<StoreArt> FetchDetailsAsync(string appId)
    {
        try
        {
            var json = await TryDownloadText(AppDetailsUrl(appId)).ConfigureAwait(false);
            return json == null ? StoreArt.Empty : StoreArt.Parse(json, appId);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Logger.Warn($"Game artwork details {appId}: {ex.Message}");
            return StoreArt.Empty;
        }
    }

    private async Task<byte[]?> TryDownload(string url)
    {
        try
        {
            using var timeout = new CancellationTokenSource(RequestTimeout);
            using var response = await _http.GetAsync(url, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;
            var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            if (bytes.Length == 0)
                return null;
            var type = response.Content.Headers.ContentType?.MediaType;
            if (type != null && !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && !LooksLikeImage(bytes))
                return null;
            if (type == null && !LooksLikeImage(bytes))
                return null;
            return ForBitmapImage(bytes, type);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Game background {url}: {ex.Message}");
            return null;
        }
    }

    private async Task<string?> TryDownloadText(string url)
    {
        try
        {
            using var timeout = new CancellationTokenSource(RequestTimeout);
            using var response = await _http.GetAsync(url, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;
            return await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Game artwork details {url}: {ex.Message}");
            return null;
        }
    }

    public static byte[]? ForBitmapImage(byte[] bytes, string? contentType)
    {
        if (!IsWebp(bytes, contentType))
            return LooksLikeImage(bytes) || (contentType != null && contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                ? bytes
                : null;

        try
        {
            using var bitmap = SKBitmap.Decode(bytes);
            if (bitmap == null)
                return null;
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 92);
            return data.ToArray();
        }
        catch (Exception ex)
        {
            Logger.Warn($"Game artwork WebP: {ex.Message}");
            return null;
        }
    }

    public static bool IsWebp(byte[] bytes, string? contentType)
    {
        if (contentType != null && contentType.Equals("image/webp", StringComparison.OrdinalIgnoreCase))
            return true;
        return bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P';
    }

    public static bool LooksLikeImage(byte[] bytes) => IsJpegOrPng(bytes) || IsWebp(bytes, null);

    public static bool IsJpegOrPng(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return true;
        return bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
    }

    private static void AddMirrors(List<string> urls, string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;
        var fastly = FastlyMirror(url);
        if (fastly != null && !urls.Contains(fastly, StringComparer.OrdinalIgnoreCase))
            urls.Add(fastly);
        if (!urls.Contains(url, StringComparer.OrdinalIgnoreCase))
            urls.Add(url);
    }
}

/// <summary>Artwork addresses from one Steam appdetails response.</summary>
public sealed class StoreArt
{
    public static StoreArt Empty { get; } = new(null, null, null, null);

    public StoreArt(string? headerImage, string? backgroundRaw, string? background, string? capsuleImage)
    {
        HeaderImage = headerImage;
        BackgroundRaw = backgroundRaw;
        Background = background;
        CapsuleImage = capsuleImage;
    }

    public string? HeaderImage { get; }
    public string? BackgroundRaw { get; }
    public string? Background { get; }
    public string? CapsuleImage { get; }

    public static StoreArt Parse(string json, string appId)
    {
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(appId))
            return Empty;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty(appId.Trim(), out var entry))
                return Empty;
            if (!entry.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True)
                return Empty;
            if (!entry.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                return Empty;

            return new StoreArt(
                ReadUrl(data, "header_image"),
                ReadUrl(data, "background_raw"),
                ReadUrl(data, "background"),
                ReadUrl(data, "capsule_image"));
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    private static string? ReadUrl(JsonElement data, string name)
    {
        if (!data.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;
        var text = value.GetString()?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
