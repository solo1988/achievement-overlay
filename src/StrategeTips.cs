using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AchievementOverlay;

public sealed class StrategeTip
{
    public string Author { get; init; } = "";
    public string Date { get; init; } = "";
    public int Hearts { get; init; }
    public string Text { get; init; } = "";
}

public sealed class StrategeTrophy
{
    public required string EnglishName { get; init; }
    public required string Slug { get; init; }
    public required string Url { get; init; }
}

/// <summary>One achievement's tips as they are stored in <c>tips/&lt;appid&gt;.json</c>.</summary>
public sealed class StrategeAchievementTips
{
    public string Status { get; set; } = "not-found";
    public string? SourceUrl { get; set; }
    public long FetchedUnix { get; set; }
    public List<StrategeTip> Tips { get; set; } = new();

    [JsonIgnore]
    public bool Found => string.Equals(Status, "ok", StringComparison.OrdinalIgnoreCase);
}

public sealed class StrategeGameTips
{
    public string AppId { get; set; } = "";
    public string GameSlug { get; set; } = "";
    public string Platform { get; set; } = "";
    public Dictionary<string, StrategeAchievementTips> Achievements { get; set; } = new(StringComparer.Ordinal);
}

public static class StrategePages
{
    public static readonly TimeSpan FoundTtl = TimeSpan.FromDays(14);
    public static readonly TimeSpan MissingTtl = TimeSpan.FromDays(7);
    public static readonly TimeSpan CrawlDelay = TimeSpan.FromSeconds(10);

    public const string UserAgent = "AchievementOverlay/1.0 (+https://github.com/solo1988/achievement-overlay)";

    private static readonly string[] Platforms = ["ps5", "pc", "ps4"];

    public static bool IsFresh(StrategeAchievementTips tips, DateTimeOffset now)
    {
        if (tips.FetchedUnix <= 0)
            return false;

        var age = now - DateTimeOffset.FromUnixTimeSeconds(tips.FetchedUnix);
        return age < (tips.Found ? FoundTtl : MissingTtl);
    }

    public static string GamePage(string platform, string gameSlug)
        => $"https://stratege.ru/{platform}/games/{gameSlug}/trophies";

    public static string TrophyList(string platform, string gameSlug)
        => $"https://stratege.ru/{platform}/games/{gameSlug}/trophies/spisok?nax=1&sort=1";

    public static string TrophyPage(string platform, string gameSlug, string trophySlug)
        => $"https://stratege.ru/{platform}/trophies/{gameSlug}/spisok/{trophySlug}?nax=1&sort_helps=3";

    public static IReadOnlyList<string> PlatformOrder => Platforms;

    /// <summary>
    /// A missing slug still answers 200 with the generic catalog ("Новости PC" / "Игры PC" / "Игры для PC").
    /// A real game page names the game in the title.
    /// </summary>
    public static bool IsGamePage(string html, string gameName)
    {
        var title = Title(html);
        if (IsGeneric(title) || IsGeneric(html.Length > 400 ? html[..400] : html))
            return false;

        return title.Contains(gameName, StringComparison.OrdinalIgnoreCase)
            || title.Contains("Трофеи", StringComparison.Ordinal);
    }

    public static bool IsTrophyPage(string html, string englishName)
    {
        var title = Title(html);
        if (IsGeneric(title))
            return false;

        return title.Contains("Трофей", StringComparison.Ordinal)
            || title.Contains(englishName, StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<StrategeTrophy> ParseTrophyList(string html, string platform, string gameSlug)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<StrategeTrophy>();
        foreach (Match match in TrophyLink.Matches(html))
        {
            var slug = WebUtility.UrlDecode(match.Groups["slug"].Value);
            if (!seen.Add(slug))
                continue;

            var raw = WebUtility.HtmlDecode(match.Groups["title"].Value);
            var english = raw.Split(" / ", 2, StringSplitOptions.None)[0].Trim();
            if (english.Length == 0)
                english = slug;

            list.Add(new StrategeTrophy
            {
                EnglishName = english,
                Slug = slug,
                Url = $"https://stratege.ru/{platform}/trophies/{gameSlug}/spisok/{slug}"
            });
        }

        return list;
    }

    public static IReadOnlyList<StrategeTip> ParseTips(string html)
    {
        var tips = new List<StrategeTip>();
        var index = 0;
        while (true)
        {
            var at = html.IndexOf("tshlsunqel_all_box", index, StringComparison.Ordinal);
            if (at < 0)
                break;

            var start = html.LastIndexOf("<div", at, StringComparison.Ordinal);
            if (start < 0)
                break;

            var block = SliceDiv(html, start);
            index = start + Math.Max(block.Length, 1);
            var tip = ParseTip(block);
            if (tip.Text.Length > 0 || tip.Author.Length > 0)
                tips.Add(tip);
        }

        return tips;
    }

    /// <summary>The next page of the same trophy, when the site splits the tips.</summary>
    public static string? NextTipsPage(string html, Uri current)
    {
        var currentPage = PageNumber(current);
        string? best = null;
        var bestPage = int.MaxValue;
        foreach (Match match in Href.Matches(html))
        {
            var raw = WebUtility.HtmlDecode(match.Groups[1].Value);
            if (!Uri.TryCreate(current, raw, out var next))
                continue;
            if (!string.Equals(next.AbsolutePath, current.AbsolutePath, StringComparison.OrdinalIgnoreCase))
                continue;

            var page = PageNumber(next);
            if (page <= currentPage || page >= bestPage)
                continue;

            bestPage = page;
            best = next.AbsoluteUri;
        }

        return best;
    }

    private static StrategeTip ParseTip(string block)
    {
        var author = "";
        var authorMatch = AuthorLink.Match(block);
        if (authorMatch.Success)
            author = WebUtility.HtmlDecode(authorMatch.Groups[1].Value).Trim();

        var date = "";
        var dateMatch = DateText.Match(block);
        if (dateMatch.Success)
            date = dateMatch.Groups[1].Value;

        var hearts = 0;
        var heartsMatch = Hearts.Match(block);
        if (heartsMatch.Success)
        {
            var number = Regex.Match(heartsMatch.Groups[1].Value, @"\d+");
            if (number.Success)
                int.TryParse(number.Value, out hearts);
        }

        var text = "";
        var textMatch = TipText.Match(block);
        if (textMatch.Success)
            text = ToPlainText(textMatch.Groups[1].Value);

        return new StrategeTip { Author = author, Date = date, Hearts = hearts, Text = text };
    }

    internal static string ToPlainText(string html)
    {
        var withBreaks = Regex.Replace(html, @"<\s*br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
        withBreaks = Regex.Replace(withBreaks, @"</\s*p\s*>", "\n", RegexOptions.IgnoreCase);
        withBreaks = Regex.Replace(withBreaks, @"<\s*img\b[^>]*>", " [изображение] ", RegexOptions.IgnoreCase);
        withBreaks = Regex.Replace(withBreaks, @"<\s*(?:spoiler|details)\b[^>]*>", " [спойлер] ", RegexOptions.IgnoreCase);
        withBreaks = Regex.Replace(withBreaks, "<[^>]+>", "");
        var decoded = WebUtility.HtmlDecode(withBreaks).Replace('\u00A0', ' ');
        var lines = decoded.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>();
        foreach (var line in lines)
        {
            var trimmed = Regex.Replace(line, @"[ \t]+", " ").Trim();
            if (trimmed.Length > 0)
                kept.Add(trimmed);
        }

        return string.Join("\n", kept).Trim();
    }

    private static string SliceDiv(string html, int start)
    {
        var depth = 0;
        var i = start;
        while (i < html.Length)
        {
            if (html.AsSpan(i).StartsWith("<div", StringComparison.OrdinalIgnoreCase)
                && (i + 4 >= html.Length || !char.IsLetter(html[i + 4])))
            {
                depth++;
                i = html.IndexOf('>', i);
                if (i < 0)
                    break;
                i++;
                continue;
            }

            if (html.AsSpan(i).StartsWith("</div", StringComparison.OrdinalIgnoreCase))
            {
                depth--;
                var end = html.IndexOf('>', i);
                if (end < 0)
                    break;
                if (depth == 0)
                    return html[start..(end + 1)];
                i = end + 1;
                continue;
            }

            i++;
        }

        return html[start..];
    }

    private static string Title(string html)
    {
        var match = TitleTag.Match(html);
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : "";
    }

    private static bool IsGeneric(string text)
        => text.Contains("Новости PC", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Игры PC", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Игры для PC", StringComparison.OrdinalIgnoreCase);

    private static int PageNumber(Uri uri)
    {
        var query = uri.Query;
        var match = Regex.Match(query, @"(?:^|[?&])page=(\d+)", RegexOptions.IgnoreCase);
        return match.Success && int.TryParse(match.Groups[1].Value, out var page) ? page : 1;
    }

    private static readonly Regex TitleTag = new(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex TrophyLink = new(@"<a[^>]+href=""[^""]*/trophies/[^/""]+/spisok/(?<slug>[^""?#]+)""[^>]*>(?<title>.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex AuthorLink = new(@"<a[^>]+href=""/users/[^""]+""[^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex DateText = new(@"(\d{2}\.\d{2}\.\d{4}\s+в\s+\d{2}:\d{2})", RegexOptions.Compiled);
    private static readonly Regex Hearts = new(@"tshlsunqel_header_hearts_box[^>]*>(.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex TipText = new(@"tshlsunqel_text[^>]*>(.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Href = new(@"href=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);
}

public sealed class StrategeTipCache
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _root;

    public StrategeTipCache(string root) => _root = root;

    public static string DefaultRoot => Path.Combine(AppContext.BaseDirectory, "tips");

    public string PathFor(string appId) => Path.Combine(_root, appId + ".json");

    public StrategeGameTips Load(string appId)
    {
        var path = PathFor(appId);
        if (!File.Exists(path))
            return new StrategeGameTips { AppId = appId };

        try
        {
            var read = JsonSerializer.Deserialize<StrategeGameTips>(File.ReadAllText(path), JsonOptions);
            return read ?? new StrategeGameTips { AppId = appId };
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Logger.Warn($"Tip cache for appid {appId} could not be read: {ex.Message}");
            return new StrategeGameTips { AppId = appId };
        }
    }

    public void Save(StrategeGameTips tips)
    {
        Directory.CreateDirectory(_root);
        var path = PathFor(tips.AppId);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(tips, JsonOptions));
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>
/// Loads every stratege.ru tip for one game, one request at a time, at least ten seconds apart.
/// </summary>
public sealed class StrategeTipService : IDisposable
{
    private readonly StrategeTipCache _cache;
    private readonly HttpClient _http;
    private readonly TimeSpan _delay;
    private readonly Func<bool> _enabled;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    public StrategeTipService(StrategeTipCache cache, HttpMessageHandler? handler, TimeSpan? delay, Func<bool> enabled)
    {
        _cache = cache;
        _delay = delay ?? StrategePages.CrawlDelay;
        _enabled = enabled;
        _http = handler == null
            ? new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
            : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(30);
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", StrategePages.UserAgent);
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/html");
    }

    public static StrategeTipService? Current { get; set; }

    public bool Enabled => _enabled();

    public void BeginLoad(
        string appId,
        string gameName,
        IReadOnlyList<(string ApiName, string EnglishName)> achievements,
        bool force,
        Action<string, StrategeAchievementTips> onOne,
        CancellationToken cancellationToken)
    {
        _ = Task.Run(() => LoadAsync(appId, gameName, achievements, force, onOne, cancellationToken));
    }

    internal async Task LoadAsync(
        string appId,
        string gameName,
        IReadOnlyList<(string ApiName, string EnglishName)> achievements,
        bool force,
        Action<string, StrategeAchievementTips> onOne,
        CancellationToken cancellationToken)
    {
        if (!_enabled())
            return;

        var stored = _cache.Load(appId);
        var now = DateTimeOffset.UtcNow;
        var pending = new List<(string ApiName, string EnglishName)>();
        foreach (var achievement in achievements)
        {
            if (!force
                && stored.Achievements.TryGetValue(achievement.ApiName, out var cached)
                && StrategePages.IsFresh(cached, now))
            {
                onOne(achievement.ApiName, cached);
                continue;
            }

            pending.Add(achievement);
        }

        if (pending.Count == 0)
            return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var slug = StrategeSlug.FromDisplayName(gameName);
            if (slug.Length == 0)
            {
                RememberMissing(stored, appId, pending, onOne);
                return;
            }

            var (platform, listHtml) = await ResolvePlatformAsync(slug, gameName, cancellationToken).ConfigureAwait(false);
            if (platform == null || listHtml == null)
            {
                RememberMissing(stored, appId, pending, onOne);
                return;
            }

            stored.AppId = appId;
            stored.GameSlug = slug;
            stored.Platform = platform;
            var trophies = StrategePages.ParseTrophyList(listHtml, platform, slug);
            var byName = new Dictionary<string, StrategeTrophy>(StringComparer.OrdinalIgnoreCase);
            foreach (var trophy in trophies)
                byName.TryAdd(StrategeSlug.Fold(trophy.EnglishName), trophy);

            foreach (var achievement in pending)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var tips = await LoadOneAsync(platform, slug, achievement.EnglishName, byName, cancellationToken).ConfigureAwait(false);
                stored.Achievements[achievement.ApiName] = tips;
                _cache.Save(stored);
                onOne(achievement.ApiName, tips);
            }
        }
        catch (OperationCanceledException)
        {
            // The window moved on to another game.
        }
        catch (Exception ex)
        {
            Logger.Warn($"Stratege tips for appid {appId} stopped: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<(string? Platform, string? ListHtml)> ResolvePlatformAsync(string slug, string gameName, CancellationToken cancellationToken)
    {
        foreach (var platform in StrategePages.PlatformOrder)
        {
            var page = await GetAsync(StrategePages.GamePage(platform, slug), cancellationToken).ConfigureAwait(false);
            if (page == null || !StrategePages.IsGamePage(page, gameName))
            {
                Logger.Info($"Stratege {platform} has no page for '{gameName}' ({slug}).");
                continue;
            }

            var list = await GetAsync(StrategePages.TrophyList(platform, slug), cancellationToken).ConfigureAwait(false);
            if (list == null)
                continue;

            Logger.Info($"Stratege tips: {gameName} on {platform} ({slug}).");
            return (platform, list);
        }

        return (null, null);
    }

    private async Task<StrategeAchievementTips> LoadOneAsync(
        string platform,
        string gameSlug,
        string englishName,
        Dictionary<string, StrategeTrophy> byName,
        CancellationToken cancellationToken)
    {
        var folded = StrategeSlug.Fold(englishName);
        if (!byName.TryGetValue(folded, out var trophy))
        {
            var guessed = StrategeSlug.FromDisplayName(englishName);
            trophy = new StrategeTrophy
            {
                EnglishName = englishName,
                Slug = guessed,
                Url = $"https://stratege.ru/{platform}/trophies/{gameSlug}/spisok/{guessed}"
            };
        }

        var url = trophy.Url + "?nax=1&sort_helps=3";
        var html = await GetAsync(url, cancellationToken).ConfigureAwait(false);
        if (html == null || !StrategePages.IsTrophyPage(html, englishName))
        {
            return new StrategeAchievementTips
            {
                Status = "not-found",
                SourceUrl = trophy.Url,
                FetchedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
        }

        var tips = new List<StrategeTip>(StrategePages.ParseTips(html));
        var pageUrl = url;
        for (var page = 0; page < 20; page++)
        {
            var next = StrategePages.NextTipsPage(html, new Uri(pageUrl));
            if (next == null)
                break;

            html = await GetAsync(next, cancellationToken).ConfigureAwait(false);
            if (html == null)
                break;

            pageUrl = next;
            tips.AddRange(StrategePages.ParseTips(html));
        }

        return new StrategeAchievementTips
        {
            Status = "ok",
            SourceUrl = trophy.Url,
            FetchedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Tips = tips
        };
    }

    private void RememberMissing(
        StrategeGameTips stored,
        string appId,
        IReadOnlyList<(string ApiName, string EnglishName)> pending,
        Action<string, StrategeAchievementTips> onOne)
    {
        stored.AppId = appId;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (var achievement in pending)
        {
            var tips = new StrategeAchievementTips { Status = "not-found", FetchedUnix = now };
            stored.Achievements[achievement.ApiName] = tips;
            onOne(achievement.ApiName, tips);
        }

        _cache.Save(stored);
    }

    private async Task<string?> GetAsync(string url, CancellationToken cancellationToken)
    {
        var wait = _lastRequest + _delay - DateTimeOffset.UtcNow;
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken).ConfigureAwait(false);

        _lastRequest = DateTimeOffset.UtcNow;
        try
        {
            Logger.Info($"Stratege GET {url}");
            return await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Stratege request failed for '{url}': {ex.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }
}
