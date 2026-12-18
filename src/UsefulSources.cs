using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AchievementOverlay;

public sealed class MapCard
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public string LocalImage { get; set; } = "";
}

public sealed class GuideCard
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string Date { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed class HltbTimes
{
    public string GameName { get; set; } = "";
    public double MainHours { get; set; }
    public double ExtraHours { get; set; }
    public double CompleteHours { get; set; }

    public string Compact()
    {
        static string Hours(double value) => value <= 0 ? "—" : $"{value:0.#}ч";
        return $"HLTB: {Hours(MainHours)} / {Hours(ExtraHours)}";
    }
}

/// <summary>Pure parsers for the «Полезное» pages. Network stays outside this type.</summary>
public static class UsefulSources
{
    public static bool IsClientChallenge(string? html)
        => !string.IsNullOrEmpty(html) && html.Contains("Client Challenge", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<MapCard> ParseMapMaster(string html)
    {
        var fromJson = ParseMapMasterInertia(html);
        return fromJson.Count > 0 ? fromJson : ParseMapMasterHtml(html);
    }

    public static IReadOnlyList<MapCard> ParseMapMasterInertia(string html)
    {
        var match = Regex.Match(html ?? "", @"id=""app""[^>]*data-page=""([^""]*)""", RegexOptions.IgnoreCase);
        if (!match.Success)
            match = Regex.Match(html ?? "", @"data-page=""([^""]*)""[^>]*id=""app""", RegexOptions.IgnoreCase);
        if (!match.Success)
            return [];

        var json = WebUtility.HtmlDecode(match.Groups[1].Value);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("props", out var props))
                return [];
            var gameHash = "";
            if (props.TryGetProperty("game", out var game) && game.TryGetProperty("hash", out var hash))
                gameHash = hash.GetString() ?? "";
            if (!props.TryGetProperty("maps", out var maps) || maps.ValueKind != JsonValueKind.Array)
                return [];

            var cards = new List<(int Order, MapCard Card)>();
            foreach (var map in maps.EnumerateArray())
            {
                var published = !map.TryGetProperty("published", out var flag) || flag.ValueKind != JsonValueKind.False;
                if (!published)
                    continue;
                var mapHash = map.TryGetProperty("hash", out var h) ? h.GetString() ?? "" : "";
                var title = map.TryGetProperty("title", out var t) ? t.GetString() ?? mapHash : mapHash;
                var logo = map.TryGetProperty("logo", out var logoEl) ? logoEl.GetString() ?? "" : "";
                var order = map.TryGetProperty("order", out var orderEl) && orderEl.TryGetInt32(out var n) ? n : 0;
                if (mapHash.Length == 0)
                    continue;
                cards.Add((order, new MapCard
                {
                    Title = title,
                    Url = $"https://mapmaster.io/games/{gameHash}/maps/{mapHash}",
                    ImageUrl = logo.Length == 0 ? "" : logo.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? logo : "https://mapmaster.io" + logo
                }));
            }

            return cards.OrderBy(pair => pair.Order).Select(pair => pair.Card).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static IReadOnlyList<MapCard> ParseMapMasterHtml(string html)
    {
        var list = new List<MapCard>();
        foreach (Match match in Regex.Matches(html ?? "", @"<a[^>]+href=""([^""]*\/maps\/[^""]+)""[^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var inner = match.Groups[2].Value;
            var img = Regex.Match(inner, @"<img[^>]+src=""([^""]+)""", RegexOptions.IgnoreCase);
            var heading = Regex.Match(inner, @"<h2[^>]*>(.*?)</h2>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var title = WebUtility.HtmlDecode(Regex.Replace(heading.Success ? heading.Groups[1].Value : "", "<[^>]+>", "")).Trim();
            if (title.Length == 0)
                continue;
            list.Add(new MapCard
            {
                Title = title,
                Url = Absolute(match.Groups[1].Value, "https://mapmaster.io"),
                ImageUrl = img.Success ? Absolute(img.Groups[1].Value, "https://mapmaster.io") : ""
            });
        }

        return list;
    }

    public static IReadOnlyList<MapCard> ParseMapGenie(string html)
    {
        if (IsClientChallenge(html))
            return [];

        var list = new List<MapCard>();
        foreach (Match match in Regex.Matches(html ?? "", @"<a[^>]*class=""[^""]*card[^""]*game-item[^""]*""[^>]*href=""([^""]*\/maps\/[^""]+)""[^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var inner = match.Groups[2].Value;
            var img = Regex.Match(inner, @"<img[^>]*class=""[^""]*card-img-top[^""]*""[^>]*src=""([^""]+)""", RegexOptions.IgnoreCase);
            if (!img.Success)
                img = Regex.Match(inner, @"<img[^>]+src=""([^""]+)""", RegexOptions.IgnoreCase);
            var title = Regex.Match(inner, @"<h4[^>]*class=""[^""]*card-title[^""]*""[^>]*>(.*?)</h4>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var name = WebUtility.HtmlDecode(Regex.Replace(title.Success ? title.Groups[1].Value : "", "<[^>]+>", "")).Trim();
            if (name.Length == 0)
                continue;
            list.Add(new MapCard
            {
                Title = name,
                Url = Absolute(match.Groups[1].Value, "https://mapgenie.io"),
                ImageUrl = img.Success ? img.Groups[1].Value : ""
            });
        }

        return list;
    }

    public static IReadOnlyList<GuideCard> ParsePowerPyx(string html, string gameName)
    {
        var list = new List<GuideCard>();
        foreach (Match match in Regex.Matches(html ?? "", @"<article[^>]*class=""[^""]*entry[^""]*""[^>]*>(.*?)</article>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var inner = match.Groups[1].Value;
            var link = Regex.Match(inner, @"<a[^>]*class=""[^""]*entry-title-link[^""]*""[^>]*href=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!link.Success)
                continue;
            var title = WebUtility.HtmlDecode(Regex.Replace(link.Groups[2].Value, "<[^>]+>", "")).Trim();
            if (!MentionsGame(title, gameName))
                continue;
            var time = Regex.Match(inner, @"<time[^>]*class=""[^""]*entry-time[^""]*""[^>]*>(.*?)</time>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            list.Add(new GuideCard
            {
                Title = title,
                Url = link.Groups[1].Value,
                Date = WebUtility.HtmlDecode(Regex.Replace(time.Success ? time.Groups[1].Value : "", "<[^>]+>", "")).Trim(),
                Source = LinkTemplates.PowerPyx
            });
        }

        return list;
    }

    public static IReadOnlyList<GuideCard> ParsePowerPyxJson(string json, string gameName)
    {
        var list = new List<GuideCard>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return list;
            foreach (var post in doc.RootElement.EnumerateArray())
            {
                var title = post.TryGetProperty("title", out var titleEl) && titleEl.TryGetProperty("rendered", out var rendered)
                    ? WebUtility.HtmlDecode(rendered.GetString() ?? "")
                    : "";
                var link = post.TryGetProperty("link", out var linkEl) ? linkEl.GetString() ?? "" : "";
                var date = post.TryGetProperty("date", out var dateEl) ? dateEl.GetString() ?? "" : "";
                if (!MentionsGame(title, gameName) || link.Length == 0)
                    continue;
                list.Add(new GuideCard { Title = title, Url = link, Date = date, Source = LinkTemplates.PowerPyx });
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return list;
    }

    public static IReadOnlyList<GuideCard> ParseStopGame(string html)
    {
        var list = new List<GuideCard>();
        foreach (Match match in Regex.Matches(html ?? "", @"<article[^>]*data-material-card[^>]*>(.*?)</article>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var inner = match.Groups[1].Value;
            var link = Regex.Match(inner, @"<a[^>]+href=""(/show/[^""]+)""[^>]*>", RegexOptions.IgnoreCase);
            if (!link.Success)
                continue;
            var label = Regex.Match(link.Value, @"aria-label=""([^""]*)""", RegexOptions.IgnoreCase);
            var title = label.Success ? WebUtility.HtmlDecode(label.Groups[1].Value).Trim() : "";
            const string prefix = "Прохождение: ";
            if (title.StartsWith(prefix, StringComparison.Ordinal))
                title = title[prefix.Length..].Trim();
            if (title.Length == 0)
            {
                var heading = Regex.Match(inner, @"<h[123][^>]*>(.*?)</h[123]>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                title = WebUtility.HtmlDecode(Regex.Replace(heading.Success ? heading.Groups[1].Value : "", "<[^>]+>", "")).Trim();
            }

            list.Add(new GuideCard
            {
                Title = title.Length == 0 ? "Прохождение" : title,
                Url = "https://stopgame.ru" + link.Groups[1].Value,
                Source = LinkTemplates.StopGame
            });
        }

        return list;
    }

    public static HltbTimes? ParseHltb(string json, string gameName)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return null;
            JsonElement? best = null;
            foreach (var row in data.EnumerateArray())
            {
                var name = row.TryGetProperty("game_name", out var nameEl) ? nameEl.GetString() ?? "" : "";
                if (best == null || name.Equals(gameName, StringComparison.OrdinalIgnoreCase))
                {
                    best = row;
                    if (name.Equals(gameName, StringComparison.OrdinalIgnoreCase))
                        break;
                }
            }

            if (best == null)
                return null;
            var chosen = best.Value;
            return new HltbTimes
            {
                GameName = chosen.TryGetProperty("game_name", out var n) ? n.GetString() ?? "" : "",
                MainHours = Hours(chosen, "comp_main"),
                ExtraHours = Hours(chosen, "comp_plus"),
                CompleteHours = Hours(chosen, "comp_100")
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static (string Token, string Key, string Value) ParseHltbInit(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var token = root.TryGetProperty("token", out var t) ? t.GetString() ?? "" : "";
            var key = root.TryGetProperty("hpKey", out var k) ? k.GetString() ?? "" : "";
            var value = root.TryGetProperty("hpVal", out var v) ? v.GetString() ?? "" : "";
            return (token, key, value);
        }
        catch (JsonException)
        {
            return ("", "", "");
        }
    }

    private static double Hours(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
            return 0;
        var raw = value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : 0;
        if (raw <= 0)
            return 0;
        return raw > 1000 ? raw / 3600.0 : raw;
    }

    public static IReadOnlyList<GuideCard> ParseGuideLinks(string html, string source, string host)
    {
        var list = new List<GuideCard>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Regex.Matches(html ?? "", @"href=""([^""]+)""", RegexOptions.IgnoreCase))
        {
            var href = WebUtility.HtmlDecode(match.Groups[1].Value);
            if (!href.Contains(host, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!href.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                href = "https://" + host.TrimEnd('/') + (href.StartsWith('/') ? href : "/" + href);
            if (!seen.Add(href))
                continue;
            list.Add(new GuideCard { Title = href, Url = href, Source = source });
        }

        return list;
    }

    public static bool MentionsGame(string title, string gameName)
    {
        if (string.IsNullOrWhiteSpace(gameName))
            return true;
        if (!title.Contains(gameName, StringComparison.OrdinalIgnoreCase))
            return false;
        // "Elden Ring Nightreign" contains the shorter name and is a different game.
        return !(gameName.Equals("Elden Ring", StringComparison.OrdinalIgnoreCase)
            && title.Contains("Nightreign", StringComparison.OrdinalIgnoreCase));
    }

    private static string Absolute(string url, string origin)
    {
        if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return url;
        if (url.StartsWith("//", StringComparison.Ordinal))
            return "https:" + url;
        if (!url.StartsWith('/'))
            url = "/" + url;
        return origin + url;
    }
}
