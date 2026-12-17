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

    /// <summary>A file under <c>tips/images/&lt;appid&gt;/</c>, written while the tip was collected.</summary>
    public string? LocalPath { get; set; }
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
    /// v1.0.6 wrote tips without this field, and those parses are discarded.
    /// Schema 2 kept the words but dropped gallery pictures wrapped in an anchor. Those files stay
    /// readable and ask for «Обновить подсказки» until a collection rewrites them at <see cref="CurrentSchema"/>.
    /// </summary>
    public const int CurrentSchema = 3;

    public bool NeedsImageRefresh => Schema > 0 && Schema < CurrentSchema;

    public int Schema { get; set; }
    public string AppId { get; set; } = "";
    public string GameSlug { get; set; } = "";
    public string Platform { get; set; } = "";
    public Dictionary<string, StrategeAchievementTips> Achievements { get; set; } = new(StringComparer.Ordinal);
}

public static class StrategePages
{
    public static readonly TimeSpan CrawlDelay = TimeSpan.FromSeconds(10);

    /// <summary>Picture files, not HTML pages. Short enough to finish a tip, long enough to be a guest.</summary>
    public static readonly TimeSpan ImageDelay = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan StaleAfter = TimeSpan.FromDays(30);

    public const string UserAgent = "AchievementOverlay/1.0 (+https://github.com/solo1988/achievement-overlay)";

    private static readonly string[] Platforms = ["ps5", "pc", "w10", "ps4"];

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
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<StrategeTrophy>();
        void Add(string slug, string english, string url)
        {
            if (slug.Length == 0 || !seen.Add(slug))
                return;

            list.Add(new StrategeTrophy
            {
                EnglishName = english,
                Slug = slug,
                Url = url
            });
        }

        // Anchor text carries "English / Russian". Some games never emit that anchor: the whole
        // list is a gjs_tlinks map of /trophies/<game>/<list>/<slug>, and <list> is not always spisok.
        foreach (Match match in TrophyLink.Matches(html))
        {
            if (!SameGame(match, platform, gameSlug))
                continue;

            var slug = WebUtility.UrlDecode(match.Groups["slug"].Value);
            var raw = WebUtility.HtmlDecode(Regex.Replace(match.Groups["title"].Value, "<[^>]+>", ""));
            var english = raw.Split(" / ", 2, StringSplitOptions.None)[0].Trim();
            if (english.Length == 0)
                english = slug;

            Add(slug, english, Absolute(match.Groups["path"].Value));
        }

        foreach (Match match in TrophyPath.Matches(html))
        {
            if (!SameGame(match, platform, gameSlug))
                continue;

            var slug = WebUtility.UrlDecode(match.Groups["slug"].Value);
            Add(slug, "", Absolute(match.Groups["path"].Value));
        }

        return list;
    }

    /// <summary>
    /// Other trophy lists linked from the game page, such as Split Fiction's «китай» list.
    /// Sort and filter URLs carry a query and are not separate lists.
    /// </summary>
    public static IReadOnlyList<string> ListPages(string html, string platform, string gameSlug)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (Match match in ListTab.Matches(html))
        {
            if (!SameGame(match, platform, gameSlug))
                continue;

            var url = Absolute(match.Groups["href"].Value);
            if (seen.Add(url))
                list.Add(url);
        }

        return list;
    }

    /// <summary>
    /// Keyed by the English name and by the slug, so a gjs_tlinks entry that has no display text
    /// still matches the achievement the slug was built from.
    /// </summary>
    public static Dictionary<string, StrategeTrophy> Index(IReadOnlyList<StrategeTrophy> trophies)
    {
        var index = new Dictionary<string, StrategeTrophy>(StringComparer.OrdinalIgnoreCase);
        foreach (var trophy in trophies)
        {
            if (trophy.EnglishName.Length > 0)
                index.TryAdd(StrategeSlug.Fold(trophy.EnglishName), trophy);
            index.TryAdd(trophy.Slug, trophy);
        }

        return index;
    }

    public static bool TryFind(IReadOnlyDictionary<string, StrategeTrophy> index, string englishName, out StrategeTrophy? trophy)
    {
        if (index.TryGetValue(StrategeSlug.Fold(englishName), out trophy))
            return true;

        var slug = StrategeSlug.FromDisplayName(englishName);
        return slug.Length > 0 && index.TryGetValue(slug, out trophy);
    }

    private static bool SameGame(Match match, string platform, string gameSlug)
        => match.Groups["platform"].Value.Equals(platform, StringComparison.OrdinalIgnoreCase)
            && match.Groups["game"].Value.Equals(gameSlug, StringComparison.OrdinalIgnoreCase);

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
                var src = BestImageUrl(tag);
                if (!string.IsNullOrEmpty(src))
                    parts.Add(new StrategePart { Kind = "image", Url = Absolute(src), Text = "" });
            }
            else if (name is "a")
            {
                Flush();
                var close = html.IndexOf("</a>", end, StringComparison.OrdinalIgnoreCase);
                var inner = close < 0 ? "" : html[(end + 1)..close];
                var href = Attr(tag, "href");
                var image = FirstImage(inner);
                if (image != null)
                {
                    // The anchor is the full-size file. The img is the gallery thumbnail.
                    var chosen = IsImageUrl(href) ? href! : image;
                    parts.Add(new StrategePart { Kind = "image", Url = Absolute(chosen), Text = "" });
                    var label = Plain(Regex.Replace(inner, @"<img\b[^>]*>", "", RegexOptions.IgnoreCase));
                    if (label.Length > 0 && !string.IsNullOrEmpty(href) && !IsImageUrl(href))
                        parts.Add(new StrategePart { Kind = "link", Text = label, Url = Absolute(href) });
                    else if (label.Length > 0)
                        parts.Add(new StrategePart { Kind = "text", Text = label });
                }
                else
                {
                    var label = Plain(inner);
                    if (label.Length > 0)
                        parts.Add(new StrategePart { Kind = "link", Text = label, Url = string.IsNullOrEmpty(href) ? null : Absolute(href) });
                }

                i = close < 0 ? end + 1 : close + 4;
                continue;
            }
            else if (BackgroundUrl(tag) is { Length: > 0 } background)
            {
                Flush();
                parts.Add(new StrategePart { Kind = "image", Url = Absolute(background), Text = "" });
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

    private static readonly string[] LazyImageAttrs = ["data-src", "data-original", "data-lazy-src", "data-image"];

    /// <summary>
    /// The address to keep. A wrapping link to a picture beats the thumbnail in the tag, and a
    /// lazy-load attribute beats a placeholder <c>src</c>.
    /// </summary>
    private static string? BestImageUrl(string tag)
    {
        foreach (var name in LazyImageAttrs)
        {
            var value = Attr(tag, name);
            if (!string.IsNullOrWhiteSpace(value) && !IsPlaceholder(value))
                return value;
        }

        var src = Attr(tag, "src");
        if (!string.IsNullOrWhiteSpace(src) && !IsPlaceholder(src))
            return src;

        return BackgroundUrl(tag);
    }

    private static string? FirstImage(string html)
    {
        var match = Regex.Match(html, @"<img\b[^>]*>", RegexOptions.IgnoreCase);
        return match.Success ? BestImageUrl(match.Value) : BackgroundUrl(html);
    }

    private static string? BackgroundUrl(string? tag)
    {
        if (string.IsNullOrEmpty(tag))
            return null;

        var match = Regex.Match(tag, @"background-image\s*:\s*url\(\s*['""]?([^'"")\s]+)", RegexOptions.IgnoreCase);
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : null;
    }

    private static bool IsImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        var path = url.Split('?', '#')[0];
        return path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPlaceholder(string url)
    {
        var path = url.Split('?', '#')[0];
        return path.Contains("blank", StringComparison.OrdinalIgnoreCase)
            || path.Contains("pixel", StringComparison.OrdinalIgnoreCase)
            || path.Contains("spacer", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);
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
    private static readonly Regex TrophyLink = new(
        @"<a[^>]+href=""(?:https?://stratege\.ru)?(?<path>/(?<platform>[a-z0-9\-]+)/trophies/(?<game>[^/""]+)/(?<list>[^/""]+)/(?<slug>[^/""?#]+))""[^>]*>(?<title>.*?)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex TrophyPath = new(
        @"(?<path>/(?<platform>[a-z0-9\-]+)/trophies/(?<game>[^/""]+)/(?<list>[^/""]+)/(?<slug>[^/""?#]+))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ListTab = new(
        @"href=""(?<href>/(?<platform>[a-z0-9\-]+)/games/(?<game>[^/""]+)/trophies/(?<alias>[^/""?#]+))""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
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
            // Schema 1 and the missing field are the parses that stored an avatar tag as the author.
            if (read == null || read.Schema < 2)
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
        if (tips.Schema == 0 || tips.Schema >= StrategeGameTips.CurrentSchema)
            tips.Schema = StrategeGameTips.CurrentSchema;
        var path = PathFor(tips.AppId);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(tips, JsonOptions));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Writes one achievement into the file as it stands on disk now. Saving a snapshot taken before
    /// the gate would drop tips that were stored while this collection waited.
    /// </summary>
    public void SaveAchievement(string appId, string apiName, StrategeAchievementTips tips, string? gameSlug, string? platform)
    {
        var current = Load(appId);
        current.AppId = appId;
        if (!string.IsNullOrEmpty(gameSlug))
            current.GameSlug = gameSlug;
        if (!string.IsNullOrEmpty(platform))
            current.Platform = platform;
        current.Achievements[apiName] = tips;
        Save(current);
    }

    public string ImagesDirectory(string appId) => Path.Combine(_root, "images", appId);

    /// <summary>A finished collection stored the pictures, so the refresh hint can go.</summary>
    public void MarkCurrent(string appId)
    {
        var current = Load(appId);
        current.AppId = appId;
        current.Schema = StrategeGameTips.CurrentSchema;
        Save(current);
    }
}

/// <summary>What the header button should say. Opening a list never fetches; only a click does.</summary>
public sealed class TipHeaderState
{
    public static readonly TipHeaderState Hidden = new();

    public bool Visible { get; init; }
    public string ButtonText { get; init; } = "";
    public string? Label { get; init; }
    public bool Highlighted { get; init; }
    public bool Enabled { get; init; }

    public static TipHeaderState Describe(bool featureEnabled, StrategeGameTips cache, DateTimeOffset now, bool running, int done, int total)
    {
        if (!featureEnabled)
            return Hidden;

        if (running)
        {
            return new TipHeaderState
            {
                Visible = true,
                ButtonText = $"Сбор… {done}/{total}",
                Enabled = false
            };
        }

        var newest = NewestFetch(cache);
        if (newest == null)
        {
            return new TipHeaderState
            {
                Visible = true,
                ButtonText = "Собрать подсказки",
                Label = "Подсказки ещё не собраны",
                Highlighted = true,
                Enabled = true
            };
        }

        var stale = now - newest.Value > StrategePages.StaleAfter;
        var pictures = cache.NeedsImageRefresh;
        var stamp = newest.Value.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
        var label = pictures
            ? $"Собраны: {stamp} · есть новые картинки — обновите"
            : stale ? $"Собраны: {stamp} · устарели" : $"Собраны: {stamp}";
        return new TipHeaderState
        {
            Visible = true,
            ButtonText = "Обновить подсказки",
            Label = label,
            Highlighted = stale || pictures,
            Enabled = true
        };
    }

    public static DateTimeOffset? NewestFetch(StrategeGameTips cache)
    {
        long newest = 0;
        foreach (var tips in cache.Achievements.Values)
        {
            if (tips.FetchedUnix > newest)
                newest = tips.FetchedUnix;
        }

        return newest > 0 ? DateTimeOffset.FromUnixTimeSeconds(newest) : null;
    }
}

public sealed class TipJobUpdate
{
    public required string AppId { get; init; }
    public required bool Running { get; init; }
    public required int Done { get; init; }
    public required int Total { get; init; }
    public string? ApiName { get; init; }
    public StrategeAchievementTips? Tips { get; init; }
}

/// <summary>
/// One collection per game, queued on a single gate so requests stay ten seconds apart. Closing a
/// window drops its listener and leaves the collection running.
/// </summary>
public sealed class StrategeTipService : IDisposable
{
    private readonly StrategeTipCache _cache;
    private readonly HttpClient _http;
    private readonly TimeSpan _delay;
    private readonly Func<bool> _enabled;
    private readonly Func<StrategeSources> _sources;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _sync = new();
    private readonly Dictionary<string, Collection> _running = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Action<TipJobUpdate>>> _listeners = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _lifetime = new();
    private DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    public StrategeTipService(
        StrategeTipCache cache,
        HttpMessageHandler? handler,
        TimeSpan? delay,
        Func<bool> enabled,
        Func<StrategeSources>? sources = null)
    {
        _cache = cache;
        _delay = delay ?? StrategePages.CrawlDelay;
        _enabled = enabled;
        _sources = sources ?? (() => StrategeSources.Default);
        _http = handler == null
            ? new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
            : new HttpClient(handler);
        // A full trophy page can take the better part of a minute. 30s was cutting those off.
        _http.Timeout = TimeSpan.FromSeconds(90);
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", StrategePages.UserAgent);
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/html");
    }

    public static StrategeTipService? Current { get; set; }

    public bool Enabled => _enabled();

    public StrategeTipCache Cache => _cache;

    public bool IsCollecting(string appId)
    {
        lock (_sync)
            return _running.ContainsKey(appId);
    }

    public bool TryGetProgress(string appId, out int done, out int total)
    {
        lock (_sync)
        {
            if (_running.TryGetValue(appId, out var job))
            {
                done = job.Done;
                total = job.Total;
                return true;
            }
        }

        done = 0;
        total = 0;
        return false;
    }

    /// <summary>
    /// Hears a collection that is already running, or one that starts later. Disposing the subscription
    /// stops the callbacks and leaves the collection itself running.
    /// </summary>
    public TipSubscription Subscribe(string appId, Action<TipJobUpdate> onUpdate)
    {
        lock (_sync)
        {
            if (!_listeners.TryGetValue(appId, out var list))
                _listeners[appId] = list = new List<Action<TipJobUpdate>>();
            list.Add(onUpdate);
        }

        return new TipSubscription(this, appId, onUpdate);
    }

    /// <summary>
    /// Fetches every achievement, including ones already stored as not found. A second call for the
    /// same game does nothing while the first collection is still running.
    /// </summary>
    public void BeginCollect(string appId, string gameName, IReadOnlyList<(string ApiName, string EnglishName)> achievements)
    {
        if (!_enabled() || achievements.Count == 0)
            return;

        Collection job;
        lock (_sync)
        {
            if (_running.ContainsKey(appId))
                return;

            job = new Collection
            {
                AppId = appId,
                GameName = gameName,
                Total = achievements.Count
            };
            _running[appId] = job;
        }

        Publish(job, null, null);
        var pending = achievements.ToList();
        _ = Task.Run(() => RunAsync(job, pending));
    }

    internal void Unsubscribe(string appId, Action<TipJobUpdate> onUpdate)
    {
        lock (_sync)
        {
            if (!_listeners.TryGetValue(appId, out var list))
                return;

            list.Remove(onUpdate);
            if (list.Count == 0)
                _listeners.Remove(appId);
        }
    }

    private async Task RunAsync(Collection job, List<(string ApiName, string EnglishName)> achievements)
    {
        var held = false;
        try
        {
            await _gate.WaitAsync(_lifetime.Token).ConfigureAwait(false);
            held = true;
            await CollectAsync(job, achievements).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The service is shutting down. Tips already saved stay in the file.
        }
        catch (Exception ex)
        {
            Logger.Warn($"Stratege tips for appid {job.AppId} stopped: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (held)
                _gate.Release();
            Finish(job);
        }
    }

    private async Task CollectAsync(Collection job, List<(string ApiName, string EnglishName)> achievements)
    {
        // Inside the gate. Anything read before the wait is stale and must not be written back.
        _cache.Load(job.AppId);
        var pending = achievements.ToList();

        var slug = StrategeSlug.FromDisplayName(job.GameName);
        if (slug.Length == 0)
        {
            StoreMissing(job, pending, null, null);
            return;
        }

        var (platform, trophies) = await ResolvePlatformAsync(job.AppId, slug, job.GameName, _lifetime.Token).ConfigureAwait(false);
        if (platform == null || trophies == null)
        {
            StoreMissing(job, pending, slug, null);
            _cache.MarkCurrent(job.AppId);
            return;
        }

        var byName = StrategePages.Index(trophies);

        foreach (var achievement in pending)
        {
            _lifetime.Token.ThrowIfCancellationRequested();
            var tips = await LoadOneAsync(job.AppId, platform, slug, achievement.EnglishName, byName, _lifetime.Token).ConfigureAwait(false);
            _cache.SaveAchievement(job.AppId, achievement.ApiName, tips, slug, platform);
            job.Done++;
            Publish(job, achievement.ApiName, tips);
        }

        _cache.MarkCurrent(job.AppId);
    }

    private void StoreMissing(
        Collection job,
        IReadOnlyList<(string ApiName, string EnglishName)> pending,
        string? slug,
        string? platform)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (var achievement in pending)
        {
            var tips = new StrategeAchievementTips { Status = "not-found", FetchedUnix = now };
            _cache.SaveAchievement(job.AppId, achievement.ApiName, tips, slug, platform);
            job.Done++;
            Publish(job, achievement.ApiName, tips);
        }
    }

    private void Publish(Collection job, string? apiName, StrategeAchievementTips? tips)
    {
        List<Action<TipJobUpdate>> listeners;
        TipJobUpdate update;
        lock (_sync)
        {
            listeners = CopyListeners(job.AppId);
            update = new TipJobUpdate
            {
                AppId = job.AppId,
                Running = job.Running,
                Done = job.Done,
                Total = job.Total,
                ApiName = apiName,
                Tips = tips
            };
        }

        Notify(listeners, update);
    }

    private void Finish(Collection job)
    {
        List<Action<TipJobUpdate>> listeners;
        lock (_sync)
        {
            job.Running = false;
            _running.Remove(job.AppId);
            listeners = CopyListeners(job.AppId);
        }

        Notify(listeners, new TipJobUpdate
        {
            AppId = job.AppId,
            Running = false,
            Done = job.Done,
            Total = job.Total
        });
    }

    private List<Action<TipJobUpdate>> CopyListeners(string appId)
    {
        if (_listeners.TryGetValue(appId, out var list))
            return list.ToList();
        return new List<Action<TipJobUpdate>>();
    }

    private static void Notify(List<Action<TipJobUpdate>> listeners, TipJobUpdate update)
    {
        foreach (var listener in listeners)
        {
            try
            {
                listener(update);
            }
            catch (Exception ex)
            {
                Logger.Warn($"Stratege tip listener failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    private sealed class Collection
    {
        public required string AppId { get; init; }
        public required string GameName { get; init; }
        public int Done { get; set; }
        public int Total { get; init; }
        public bool Running { get; set; } = true;
    }

    private async Task<(string? Platform, IReadOnlyList<StrategeTrophy>? Trophies)> ResolvePlatformAsync(
        string appId,
        string slug,
        string gameName,
        CancellationToken cancellationToken)
    {
        var sources = _sources();
        var pasted = sources.OverrideFor(appId);
        if (!string.IsNullOrEmpty(pasted))
        {
            var html = await GetAsync(pasted, cancellationToken).ConfigureAwait(false);
            if (html != null)
            {
                StrategeSources.TryReadGameUrl(pasted, out var pastedPlatform, out var pastedGame);
                if (pastedPlatform.Length == 0)
                    pastedPlatform = sources.Platforms.FirstOrDefault() ?? "ps5";
                if (pastedGame.Length == 0)
                    pastedGame = slug;

                var fromPaste = new List<StrategeTrophy>();
                await AbsorbList(fromPaste, pasted, html, pastedPlatform, pastedGame, cancellationToken).ConfigureAwait(false);
                await AbsorbTabs(fromPaste, html, pastedPlatform, pastedGame, cancellationToken).ConfigureAwait(false);
                Logger.Info($"Stratege tips: {gameName} ({appId}) from pasted {pasted} ({fromPaste.Count} trophies).");
                if (fromPaste.Count > 0 || StrategePages.IsGamePage(html, gameName))
                    return (pastedPlatform, fromPaste);
            }
        }

        foreach (var platform in sources.Platforms)
        {
            var trophies = new List<StrategeTrophy>();
            var sawGame = false;
            string? used = null;
            foreach (var template in sources.ListTemplates)
            {
                var url = StrategeSources.Expand(template, platform, slug);
                var html = await GetAsync(url, cancellationToken).ConfigureAwait(false);
                if (html == null)
                    continue;

                used ??= url;
                if (StrategePages.IsGamePage(html, gameName))
                    sawGame = true;

                var before = trophies.Count;
                await AbsorbList(trophies, url, html, platform, slug, cancellationToken).ConfigureAwait(false);
                await AbsorbTabs(trophies, html, platform, slug, cancellationToken).ConfigureAwait(false);
                if (trophies.Count > before)
                    used = url;
                if (trophies.Count > 0)
                    break;
            }

            if (trophies.Count == 0 && !sawGame)
            {
                Logger.Info($"Stratege {platform} has no page for '{gameName}' ({slug}).");
                continue;
            }

            Logger.Info($"Stratege tips: {gameName} on {platform} ({slug}) from {used} ({trophies.Count} trophies).");
            return (platform, trophies);
        }

        return (null, null);
    }

    private async Task AbsorbTabs(
        List<StrategeTrophy> trophies,
        string html,
        string platform,
        string gameSlug,
        CancellationToken cancellationToken)
    {
        foreach (var extra in StrategePages.ListPages(html, platform, gameSlug))
        {
            var extraHtml = await GetAsync(extra, cancellationToken).ConfigureAwait(false);
            if (extraHtml == null)
                continue;

            var before = trophies.Count;
            await AbsorbList(trophies, extra, extraHtml, platform, gameSlug, cancellationToken).ConfigureAwait(false);
            Logger.Info($"Stratege list {extra} added {trophies.Count - before} trophies.");
        }
    }

    private async Task AbsorbList(
        List<StrategeTrophy> trophies,
        string url,
        string html,
        string platform,
        string gameSlug,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pageUrl = url;
        var pageHtml = html;
        for (var page = 0; page < 20; page++)
        {
            if (!seen.Add(pageUrl))
                break;

            Logger.Info($"Stratege list page {pageUrl}");
            foreach (var trophy in StrategePages.ParseTrophyList(pageHtml, platform, gameSlug))
            {
                if (trophies.All(existing => !existing.Slug.Equals(trophy.Slug, StringComparison.OrdinalIgnoreCase)))
                    trophies.Add(trophy);
            }

            var next = StrategePages.NextTipsPage(pageHtml, new Uri(pageUrl));
            if (next == null)
                break;

            var fetched = await GetAsync(next, cancellationToken).ConfigureAwait(false);
            if (fetched == null)
                break;

            pageUrl = next;
            pageHtml = fetched;
        }
    }

    private async Task<StrategeAchievementTips> LoadOneAsync(
        string appId,
        string platform,
        string gameSlug,
        string englishName,
        IReadOnlyDictionary<string, StrategeTrophy> byName,
        CancellationToken cancellationToken)
    {
        if (!StrategePages.TryFind(byName, englishName, out var trophy) || trophy == null)
        {
            var guessed = StrategeSlug.FromDisplayName(englishName);
            var template = _sources().TipTemplate;
            trophy = new StrategeTrophy
            {
                EnglishName = englishName,
                Slug = guessed,
                Url = StrategeSources.Expand(template, platform, gameSlug, guessed)
            };
        }

        var url = StrategeSources.TipRequest(trophy.Url);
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

        await StoreImages(appId, tips, cancellationToken).ConfigureAwait(false);
        return new StrategeAchievementTips
        {
            Status = "ok",
            SourceUrl = trophy.Url,
            FetchedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Tips = tips
        };
    }

    private async Task StoreImages(string appId, List<StrategeTip> tips, CancellationToken cancellationToken)
    {
        foreach (var tip in tips)
            await StoreImages(appId, tip, cancellationToken).ConfigureAwait(false);
    }

    private async Task StoreImages(string appId, StrategeTip tip, CancellationToken cancellationToken)
    {
        foreach (var part in tip.Parts)
        {
            if (part.Kind != "image" || string.IsNullOrWhiteSpace(part.Url))
                continue;

            part.LocalPath = await DownloadImage(appId, part.Url, cancellationToken).ConfigureAwait(false);
        }

        foreach (var reply in tip.Replies)
            await StoreImages(appId, reply, cancellationToken).ConfigureAwait(false);
    }

    private DateTimeOffset _lastImage = DateTimeOffset.MinValue;

    private async Task<string?> DownloadImage(string appId, string url, CancellationToken cancellationToken)
    {
        var pause = _delay <= TimeSpan.Zero ? TimeSpan.Zero : StrategePages.ImageDelay;
        var wait = _lastImage + pause - DateTimeOffset.UtcNow;
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken).ConfigureAwait(false);

        _lastImage = DateTimeOffset.UtcNow;
        try
        {
            Logger.Info($"Stratege image {url}");
            var bytes = await _http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
            return StrategeImageCache.Write(url, _cache.ImagesDirectory(appId), bytes);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            if (cancellationToken.IsCancellationRequested)
                throw;

            Logger.Warn($"Could not store tip image '{url}': {ex.Message}");
            return null;
        }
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
            if (cancellationToken.IsCancellationRequested)
                throw;

            Logger.Warn($"Stratege request failed for '{url}': {ex.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _http.Dispose();
        _gate.Dispose();
        _lifetime.Dispose();
    }
}

/// <summary>Unsubscribes one window. The collection keeps running for whoever is still listening.</summary>
public sealed class TipSubscription : IDisposable
{
    private readonly StrategeTipService _service;
    private readonly string _appId;
    private readonly Action<TipJobUpdate> _onUpdate;
    private int _disposed;

    internal TipSubscription(StrategeTipService service, string appId, Action<TipJobUpdate> onUpdate)
    {
        _service = service;
        _appId = appId;
        _onUpdate = onUpdate;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _service.Unsubscribe(_appId, _onUpdate);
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

        var path = PathFor(url, DirectoryPath);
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
            return Write(url, DirectoryPath, bytes);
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

    public static string? Write(string url, string directory, byte[] bytes)
    {
        if (bytes.Length == 0)
            return null;

        var path = PathFor(url, directory);
        Directory.CreateDirectory(directory);
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
        return path;
    }

    private static string PathFor(string url, string directory)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).ToLowerInvariant();
        var ext = ".img";
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var fromPath = Path.GetExtension(uri.AbsolutePath);
            if (fromPath.Length is > 1 and <= 5)
                ext = fromPath.ToLowerInvariant();
        }

        return Path.Combine(directory, hash + ext);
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
