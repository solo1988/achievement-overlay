using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace AchievementOverlay;

public sealed class SteamScreenshot
{
    public string Thumbnail { get; init; } = "";
    public string Full { get; init; } = "";
}

public sealed class SteamMovie
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Thumbnail { get; init; } = "";
    public string Hls { get; init; } = "";
    public string Dash { get; init; } = "";
}

public sealed class SteamStoreDetails
{
    public string ShortDescription { get; init; } = "";
    public string About { get; init; } = "";
    public IReadOnlyList<string> Developers { get; init; } = [];
    public IReadOnlyList<string> Publishers { get; init; } = [];
    public string ReleaseDate { get; init; } = "";
    public IReadOnlyList<string> Genres { get; init; } = [];
    public IReadOnlyList<SteamScreenshot> Screenshots { get; init; } = [];
    public IReadOnlyList<SteamMovie> Movies { get; init; } = [];
}

/// <summary>
/// Steam store details for the overlay Overview tab. JSON lives in
/// <c>cache/&lt;appid&gt;/store-details.json</c>; thumbnails in <c>cache/&lt;appid&gt;/media/</c>.
/// </summary>
public sealed class SteamStoreDetailsCache
{
    public const int MediaDownloadLimit = 6;
    public const int ThumbDecodeWidth = 240;
    public const int PreviewDecodeWidth = 960;
    public const int FullDecodeWidth = 1920;

    private readonly string _root;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, Task<SteamStoreDetails?>> _inflight = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Task<string?>> _mediaInflight = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _mediaSlots = new(MediaDownloadLimit);

    public SteamStoreDetailsCache(string root, HttpClient http)
    {
        _root = root;
        _http = http;
    }

    public static string DetailsUrl(string appId, string language) =>
        $"https://store.steampowered.com/api/appdetails?appids={appId}&cc=us&l={language}";

    public string JsonPath(string appId) => Path.Combine(_root, appId, "store-details.json");

    public string MediaPath(string appId, string fileName) => Path.Combine(_root, appId, "media", fileName);

    public static string ShotThumbName(int shot) => "shot-" + shot + "-thumb.jpg";

    public static string ShotFullName(int shot) => "shot-" + shot + "-full.jpg";

    public static string MovieThumbName(int movieId) => "movie-" + movieId + "-thumb.jpg";

    public string? ExistingMedia(string appId, string fileName) => ReadyMedia(MediaPath(appId, fileName));

    public SteamStoreDetails? Existing(string appId)
    {
        var path = JsonPath(appId);
        if (!File.Exists(path))
            return null;
        try
        {
            return Parse(File.ReadAllText(path), appId);
        }
        catch (Exception ex)
        {
            Logger.Warn($"Store details '{path}': {ex.Message}");
            return null;
        }
    }

    public Task<SteamStoreDetails?> EnsureAsync(string appId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(appId) || !appId.All(char.IsAsciiDigit))
            return Task.FromResult<SteamStoreDetails?>(null);

        var existing = Existing(appId);
        if (existing != null)
            return Task.FromResult<SteamStoreDetails?>(existing);

        return _inflight.GetOrAdd(appId, id => FetchAsync(id, cancellationToken));
    }

    public Task<string?> EnsureMediaAsync(string appId, string url, string fileName, CancellationToken cancellationToken = default)
    {
        var path = MediaPath(appId, fileName);
        var ready = ReadyMedia(path);
        if (ready != null)
            return Task.FromResult<string?>(ready);
        if (string.IsNullOrWhiteSpace(url))
            return Task.FromResult<string?>(null);

        return _mediaInflight.GetOrAdd(path, _ => DownloadMediaAsync(path, url, cancellationToken));
    }

    public async Task PrefetchScreenshotsAsync(
        string appId,
        IReadOnlyList<SteamScreenshot> shots,
        int index,
        CancellationToken cancellationToken = default)
    {
        if (shots.Count == 0)
            return;

        var tasks = new List<Task>();
        foreach (var neighbor in NeighborIndexes(index, shots.Count))
        {
            var shot = shots[neighbor];
            var number = neighbor + 1;
            if (!string.IsNullOrWhiteSpace(shot.Thumbnail))
                tasks.Add(EnsureMediaAsync(appId, shot.Thumbnail, ShotThumbName(number), cancellationToken));
            var full = string.IsNullOrWhiteSpace(shot.Full) ? shot.Thumbnail : shot.Full;
            if (!string.IsNullOrWhiteSpace(full))
                tasks.Add(EnsureMediaAsync(appId, full, ShotFullName(number), cancellationToken));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    public static IReadOnlyList<int> NeighborIndexes(int index, int count)
    {
        if (count <= 0)
            return [];
        var current = ((index % count) + count) % count;
        if (count == 1)
            return [current];
        var previous = (current - 1 + count) % count;
        var next = (current + 1) % count;
        return previous == next ? [current, previous] : [previous, current, next];
    }

    public static SteamStoreDetails? Parse(string json, string appId)
    {
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(appId))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return null;
            if (!doc.RootElement.TryGetProperty(appId.Trim(), out var entry))
                return null;
            if (!entry.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True)
                return null;
            if (!entry.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                return null;

            return new SteamStoreDetails
            {
                ShortDescription = SteamHtml.ToPlainText(ReadString(data, "short_description")),
                About = SteamHtml.ToPlainText(FirstNonEmpty(ReadString(data, "about_the_game"), ReadString(data, "detailed_description"))),
                Developers = ReadStringList(data, "developers"),
                Publishers = ReadStringList(data, "publishers"),
                ReleaseDate = ReadRelease(data),
                Genres = ReadGenres(data),
                Screenshots = ReadScreenshots(data).Select(shot => new SteamScreenshot
                {
                    Thumbnail = SteamCdn.PreferFastly(shot.Thumbnail),
                    Full = SteamCdn.PreferFastly(shot.Full)
                }).ToList(),
                Movies = ReadMovies(data).Select(movie => new SteamMovie
                {
                    Id = movie.Id,
                    Name = movie.Name,
                    Thumbnail = SteamCdn.PreferFastly(movie.Thumbnail),
                    Hls = SteamCdn.PreferFastly(movie.Hls),
                    Dash = movie.Dash
                }).ToList()
            };
        }
        catch (Exception ex)
        {
            Logger.Warn($"Store details parse {appId}: {ex.Message}");
            return null;
        }
    }

    private async Task<SteamStoreDetails?> FetchAsync(string appId, CancellationToken cancellationToken)
    {
        try
        {
            var json = await TryText(DetailsUrl(appId, "russian"), cancellationToken).ConfigureAwait(false);
            var details = json == null ? null : Parse(json, appId);
            if (details == null || string.IsNullOrWhiteSpace(details.ShortDescription))
            {
                var english = await TryText(DetailsUrl(appId, "english"), cancellationToken).ConfigureAwait(false);
                var fallback = english == null ? null : Parse(english, appId);
                if (details == null)
                    details = fallback;
                else if (fallback != null && string.IsNullOrWhiteSpace(details.ShortDescription))
                    details = MergeDescription(details, fallback);
                json = english ?? json;
            }

            if (details == null || json == null)
            {
                Logger.Warn($"Store details {appId}: could not load");
                return null;
            }

            try
            {
                var path = JsonPath(appId);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, json, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Logger.Warn($"Store details {appId}: could not write cache ({ex.Message})");
            }

            Logger.Info($"Store details {appId}: loaded ({details.Screenshots.Count} screenshots, {details.Movies.Count} movies)");
            return details;
        }
        catch (Exception ex)
        {
            Logger.Warn($"Store details {appId}: {ex.Message}");
            return null;
        }
        finally
        {
            _inflight.TryRemove(appId, out _);
        }
    }

    private static SteamStoreDetails MergeDescription(SteamStoreDetails primary, SteamStoreDetails fallback) => new()
    {
        ShortDescription = string.IsNullOrWhiteSpace(primary.ShortDescription) ? fallback.ShortDescription : primary.ShortDescription,
        About = string.IsNullOrWhiteSpace(primary.About) ? fallback.About : primary.About,
        Developers = primary.Developers.Count > 0 ? primary.Developers : fallback.Developers,
        Publishers = primary.Publishers.Count > 0 ? primary.Publishers : fallback.Publishers,
        ReleaseDate = string.IsNullOrWhiteSpace(primary.ReleaseDate) ? fallback.ReleaseDate : primary.ReleaseDate,
        Genres = primary.Genres.Count > 0 ? primary.Genres : fallback.Genres,
        Screenshots = primary.Screenshots.Count > 0 ? primary.Screenshots : fallback.Screenshots,
        Movies = primary.Movies.Count > 0 ? primary.Movies : fallback.Movies
    };

    private async Task<string?> TryText(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            using var response = await _http.GetAsync(url, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;
            return await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Store details {url}: {ex.Message}");
            return null;
        }
    }

    private async Task<string?> DownloadMediaAsync(string path, string url, CancellationToken cancellationToken)
    {
        try
        {
            await _mediaSlots.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var ready = ReadyMedia(path);
                if (ready != null)
                    return ready;

                foreach (var candidate in SteamCdn.Candidates(url))
                {
                    var bytes = await TryBytes(candidate, cancellationToken).ConfigureAwait(false);
                    if (bytes == null)
                        continue;
                    var image = GameBackgroundCache.ForBitmapImage(bytes, null);
                    if (image == null)
                        continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var temporary = path + ".tmp";
                    await File.WriteAllBytesAsync(temporary, image, cancellationToken).ConfigureAwait(false);
                    File.Move(temporary, path, overwrite: true);
                    return path;
                }

                return null;
            }
            finally
            {
                _mediaSlots.Release();
            }
        }
        finally
        {
            _mediaInflight.TryRemove(path, out _);
        }
    }

    private static string? ReadyMedia(string path)
    {
        if (!File.Exists(path))
            return null;
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (GameBackgroundCache.IsWebp(bytes, null))
            {
                var jpeg = GameBackgroundCache.ForBitmapImage(bytes, "image/webp");
                if (jpeg == null)
                {
                    File.Delete(path);
                    return null;
                }

                File.WriteAllBytes(path, jpeg);
                bytes = jpeg;
            }

            if (GameBackgroundCache.IsJpegOrPng(bytes))
                return path;

            File.Delete(path);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn($"Store media cache {path}: {ex.Message}");
            return path;
        }
    }

    private async Task<byte[]?> TryBytes(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var response = await _http.GetAsync(url, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;
            var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            return bytes.Length == 0 ? null : bytes;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Store media {url}: {ex.Message}");
            return null;
        }
    }

    private static string ReadString(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string FirstNonEmpty(string first, string second) =>
        string.IsNullOrWhiteSpace(first) ? second : first;

    private static IReadOnlyList<string> ReadStringList(JsonElement data, string name)
    {
        if (!data.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return [];
        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()?.Trim() ?? "")
            .Where(item => item.Length > 0)
            .ToList();
    }

    private static string ReadRelease(JsonElement data)
    {
        if (!data.TryGetProperty("release_date", out var release) || release.ValueKind != JsonValueKind.Object)
            return "";
        return ReadString(release, "date");
    }

    private static IReadOnlyList<string> ReadGenres(JsonElement data)
    {
        if (!data.TryGetProperty("genres", out var genres) || genres.ValueKind != JsonValueKind.Array)
            return [];
        return genres.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.Object ? ReadString(item, "description") : "")
            .Where(item => item.Length > 0)
            .ToList();
    }

    private static IReadOnlyList<SteamScreenshot> ReadScreenshots(JsonElement data)
    {
        if (!data.TryGetProperty("screenshots", out var shots) || shots.ValueKind != JsonValueKind.Array)
            return [];
        return shots.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object)
            .Select(item => new SteamScreenshot
            {
                Thumbnail = ReadString(item, "path_thumbnail"),
                Full = ReadString(item, "path_full")
            })
            .Where(item => item.Thumbnail.Length > 0 || item.Full.Length > 0)
            .ToList();
    }

    private static IReadOnlyList<SteamMovie> ReadMovies(JsonElement data)
    {
        if (!data.TryGetProperty("movies", out var movies) || movies.ValueKind != JsonValueKind.Array)
            return [];
        return movies.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object)
            .Select(item => new SteamMovie
            {
                Id = item.TryGetProperty("id", out var id) && id.TryGetInt32(out var value) ? value : 0,
                Name = ReadString(item, "name"),
                Thumbnail = ReadString(item, "thumbnail"),
                Hls = ReadString(item, "hls_h264"),
                Dash = ReadString(item, "dash_h264")
            })
            .ToList();
    }
}
