using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AchievementOverlay;

public sealed class StrategePart
{
    /// <summary>text, link, image, or spoiler.</summary>
    public string Kind { get; init; } = "text";
    public string Text { get; init; } = "";
    public string? Url { get; init; }
}

public sealed class StrategeTip
{
    public string Author { get; init; } = "";
    public string? AvatarUrl { get; init; }
    public string Date { get; init; } = "";
    public int Hearts { get; init; }
    public int Level { get; init; } = 1;

    /// <summary>Plain words of the tip. Tags are gone and entities are decoded.</summary>
    public string Text { get; init; } = "";

    public List<StrategePart> Parts { get; init; } = new();
    public List<StrategeTip> Replies { get; init; } = new();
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
    /// <summary>
    /// v1.0.6 wrote tips without this field. A file whose schema is not <see cref="CurrentSchema"/>
    /// is discarded so those broken parses are fetched again.
    /// </summary>
    public const int CurrentSchema = 2;

    public int Schema { get; set; }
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
        var flat = new List<StrategeTip>();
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
                flat.Add(tip);
        }

        return Nest(flat);
    }

    /// <summary>
    /// Replies are sibling boxes with <c>tshlsunqel_level_box_num_2</c> (and deeper), not children
    /// of the parent box. A higher level hangs under the nearest shallower tip.
    /// </summary>
    private static List<StrategeTip> Nest(List<StrategeTip> flat)
    {
        var roots = new List<StrategeTip>();
        var stack = new List<StrategeTip>();
        foreach (var tip in flat)
        {
            while (stack.Count > 0 && stack[^1].Level >= tip.Level)
                stack.RemoveAt(stack.Count - 1);

            if (stack.Count == 0)
                roots.Add(tip);
            else
                stack[^1].Replies.Add(tip);

            stack.Add(tip);
        }

        return roots;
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
        // The name lives in tshlsunqel_info. The first /users/ link in the box is the avatar,
        // and its inner HTML is the <img>, which is what used to be shown as the author.
        var info = InnerOfClass(block, "tshlsunqel_info") ?? "";
        var author = "";
        var authorMatch = AuthorLink.Match(info);
        if (authorMatch.Success)
            author = Plain(authorMatch.Groups[1].Value);

        var date = "";
        var dateMatch = DateText.Match(info);
        if (dateMatch.Success)
            date = dateMatch.Groups[1].Value;

        var hearts = 0;
        var heartsMatch = Hearts.Match(block);
        if (heartsMatch.Success)
            int.TryParse(heartsMatch.Groups[1].Value, out hearts);

        var level = 1;
        var levelMatch = Level.Match(block);
        if (levelMatch.Success)
            int.TryParse(levelMatch.Groups[1].Value, out level);

        var textHtml = InnerOfClass(block, "tshlsunqel_text") ?? "";
        var parts = ParseParts(textHtml);
        var text = PlainFromParts(parts);

        return new StrategeTip
        {
            Author = author,
            AvatarUrl = AvatarUrl(block),
            Date = date,
            Hearts = hearts,
            Level = level,
            Text = text,
            Parts = parts
        };
    }

    /// <summary>
    /// The inner HTML of the first div whose class list contains <paramref name="className"/> as a
    /// whole token. <c>tshlsunqel_text_box</c> must not count as <c>tshlsunqel_text</c>: that prefix
    /// match stopped at the header and the tip body was never read.
    /// </summary>
    private static string? InnerOfClass(string html, string className)
    {
        var index = 0;
        while (index < html.Length)
        {
            var at = html.IndexOf(className, index, StringComparison.Ordinal);
            if (at < 0)
                return null;

            var after = at + className.Length;
            if (after < html.Length && (char.IsLetterOrDigit(html[after]) || html[after] == '_'))
            {
                index = after;
                continue;
            }

            var start = html.LastIndexOf("<div", at, StringComparison.OrdinalIgnoreCase);
            if (start < 0 || start < index - 200)
            {
                index = after;
                continue;
            }

            var block = SliceDiv(html, start);
            var open = block.IndexOf('>');
            if (open < 0 || open >= block.Length - 6)
                return "";

            return block[(open + 1)..^6];
        }

        return null;
    }

    private static List<StrategePart> ParseParts(string html)
    {
        var parts = new List<StrategePart>();
        var text = new StringBuilder();
        void Flush()
        {
            var plain = WebUtility.HtmlDecode(text.ToString()).Replace('\u00A0', ' ');
            plain = Regex.Replace(plain, @"[ \t]+\n", "\n");
            plain = Regex.Replace(plain, @"\n{3,}", "\n\n");
            plain = Regex.Replace(plain, @"[ \t]{2,}", " ");
            if (plain.Trim().Length > 0)
                parts.Add(new StrategePart { Kind = "text", Text = plain.Trim() });
            text.Clear();
        }

        var i = 0;
        while (i < html.Length)
        {
            if (html[i] != '<')
            {
                text.Append(html[i++]);
                continue;
            }

            var end = html.IndexOf('>', i);
            if (end < 0)
                break;

            var tag = html[i..(end + 1)];
            var name = TagName(tag);
            if (name is "br")
            {
                text.Append('\n');
            }
            else if (name is "img")
            {
                Flush();
                var src = Attr(tag, "src");
                if (!string.IsNullOrEmpty(src))
                    parts.Add(new StrategePart { Kind = "image", Url = Absolute(src), Text = "" });
            }
            else if (name is "a")
            {
                Flush();
                var close = html.IndexOf("</a>", end, StringComparison.OrdinalIgnoreCase);
                var inner = close < 0 ? "" : html[(end + 1)..close];
                var href = Attr(tag, "href");
                var label = Plain(inner);
                if (label.Length > 0)
                    parts.Add(new StrategePart { Kind = "link", Text = label, Url = string.IsNullOrEmpty(href) ? null : Absolute(href) });
                i = close < 0 ? end + 1 : close + 4;
                continue;
            }
            else if (tag.Contains("spoiler", StringComparison.OrdinalIgnoreCase) && !tag.StartsWith("</", StringComparison.Ordinal))
            {
                Flush();
                var closeName = "</" + name;
                var close = html.IndexOf(closeName, end, StringComparison.OrdinalIgnoreCase);
                var inner = close < 0 ? "" : html[(end + 1)..close];
                var label = Plain(inner);
                if (label.Length > 0)
                    parts.Add(new StrategePart { Kind = "spoiler", Text = label });
                if (close >= 0)
                {
                    var closeEnd = html.IndexOf('>', close);
                    i = closeEnd < 0 ? html.Length : closeEnd + 1;
                    continue;
                }
            }

            i = end + 1;
        }

        Flush();
        return parts;
    }

    private static string PlainFromParts(List<StrategePart> parts)
    {
        var lines = new List<string>();
        foreach (var part in parts)
        {
            if (part.Kind is "text" or "link")
            {
                if (!string.IsNullOrWhiteSpace(part.Text))
                    lines.Add(part.Text.Trim());
            }
        }

        return string.Join("\n", lines).Trim();
    }

    private static string Plain(string html)
    {
        var stripped = Regex.Replace(html, "<[^>]+>", "");
        return WebUtility.HtmlDecode(stripped).Replace('\u00A0', ' ').Trim();
    }

    private static string? AvatarUrl(string block)
    {
        var match = Avatar.Match(block);
        if (!match.Success)
            return null;

        var src = Attr(match.Value, "src");
        return string.IsNullOrEmpty(src) ? null : Absolute(src);
    }

    private static string Absolute(string url)
    {
        if (url.StartsWith("//", StringComparison.Ordinal))
            return "https:" + url;
        if (url.StartsWith("/", StringComparison.Ordinal))
            return "https://stratege.ru" + url;
        return url;
    }

    private static string TagName(string tag)
    {
        var i = tag.StartsWith("</", StringComparison.Ordinal) ? 2 : 1;
        var end = i;
        while (end < tag.Length && char.IsLetter(tag[end]))
            end++;
        return tag[i..end].ToLowerInvariant();
    }

    private static string? Attr(string tag, string name)
    {
        var match = Regex.Match(tag, name + @"\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase);
        if (!match.Success)
            match = Regex.Match(tag, name + @"\s*=\s*'([^']*)'", RegexOptions.IgnoreCase);
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : null;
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
    private static readonly Regex Hearts = new(@"tshlsunqel_header_hearts_box""[^>]*>(\d+)\s*</div>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Level = new(@"tshlsunqel_level_box_num_(\d+)", RegexOptions.Compiled);
    private static readonly Regex Avatar = new(@"<img\b[^>]*tshlsunqel_ava_[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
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
            if (read == null || read.Schema != StrategeGameTips.CurrentSchema)
                return new StrategeGameTips { AppId = appId };

            return read;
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
        tips.Schema = StrategeGameTips.CurrentSchema;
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

/// <summary>
/// Avatars and pictures inside a tip, saved under <c>tips/avatars/</c>. A failed download leaves no file.
/// </summary>
public static class StrategeImageCache
{
    private static readonly HttpClient Http = Create();
    private static readonly SemaphoreSlim Gate = new(4);

    public static string DirectoryPath { get; set; } = Path.Combine(StrategeTipCache.DefaultRoot, "avatars");

    public static async Task<string?> EnsureAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        var path = PathFor(url);
        if (File.Exists(path) && new FileInfo(path).Length > 0)
            return path;

        var held = false;
        try
        {
            await Gate.WaitAsync().ConfigureAwait(false);
            held = true;
            if (File.Exists(path) && new FileInfo(path).Length > 0)
                return path;

            var bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
            if (bytes.Length == 0)
                return null;

            Directory.CreateDirectory(DirectoryPath);
            var temporary = path + ".tmp";
            await File.WriteAllBytesAsync(temporary, bytes).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
        {
            Logger.Warn($"Could not cache tip image '{url}': {ex.Message}");
            return null;
        }
        finally
        {
            if (held)
                Gate.Release();
        }
    }

    private static string PathFor(string url)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).ToLowerInvariant();
        var ext = ".img";
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var fromPath = Path.GetExtension(uri.AbsolutePath);
            if (fromPath.Length is > 1 and <= 5)
                ext = fromPath.ToLowerInvariant();
        }

        return Path.Combine(DirectoryPath, hash + ext);
    }

    private static HttpClient Create()
    {
        var client = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", StrategePages.UserAgent);
        return client;
    }
}
