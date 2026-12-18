namespace AchievementOverlay;

/// <summary>Values a link template can substitute. Slugs come from the English game name.</summary>
public readonly record struct LinkFields(string Game, string AppId, string Achievement)
{
    public string SlugUnderscore => StrategeSlug.FromDisplayName(Game);

    public string Slug => SlugUnderscore.Replace('_', '-');

    public string Query => string.IsNullOrWhiteSpace(Achievement) ? Game : $"{Game} {Achievement}";
}

/// <summary>
/// User-editable URL templates. Placeholders: {game} {slug} {slug_underscore} {appid} {achievement} {query}.
/// </summary>
public static class LinkTemplates
{
    public const string YouTube = "youtube";
    public const string SteamGuides = "steam";
    public const string MapGenie = "mapgenie";
    public const string MapMaster = "mapmaster";
    public const string PowerPyx = "powerpyx";
    public const string PsnProfiles = "psnprofiles";
    public const string Playground = "playground";
    public const string StopGame = "stopgame";

    public static readonly IReadOnlyList<(string Id, string Template)> Defaults =
    [
        (YouTube, "https://www.youtube.com/results?search_query={game}%20{achievement}%20achievement"),
        (SteamGuides, "https://steamcommunity.com/app/{appid}/guides/"),
        (MapGenie, "https://mapgenie.io/{slug}"),
        (MapMaster, "https://mapmaster.io/games/{slug}"),
        (PowerPyx, "https://www.powerpyx.com/?s={query}"),
        (Playground, "https://www.playground.ru/{slug_underscore}/guide"),
        (StopGame, "https://stopgame.ru/game/{slug_underscore}/solutions")
    ];

    /// <summary>Left-pane guide tiles. PSNProfiles is retired; an old config line is ignored.</summary>
    public static readonly IReadOnlyList<string> GuideSources = [PowerPyx, StopGame, Playground];

    public static readonly IReadOnlyList<string> MapSources = [MapGenie, MapMaster];

    /// <summary>Sources a game window can pin to an exact URL. Keys stay <c>appid|source</c>.</summary>
    public static readonly IReadOnlyList<string> EditableSources = [MapGenie, MapMaster, PowerPyx, StopGame, Playground];

    public static IReadOnlyList<string> DefaultLines()
        => Defaults.Select(pair => pair.Id + "=" + pair.Template).ToList();

    public static string Expand(string? template, LinkFields fields, string? slug = null, string? slugUnderscore = null)
    {
        if (string.IsNullOrEmpty(template))
            return "";

        var hyphen = slug ?? fields.Slug;
        var underscore = slugUnderscore ?? (slug == null ? fields.SlugUnderscore : slug.Replace('-', '_'));
        return template
            .Replace("{slug_underscore}", Uri.EscapeDataString(underscore), StringComparison.OrdinalIgnoreCase)
            .Replace("{slug}", Uri.EscapeDataString(hyphen), StringComparison.OrdinalIgnoreCase)
            .Replace("{appid}", Uri.EscapeDataString(fields.AppId ?? ""), StringComparison.OrdinalIgnoreCase)
            .Replace("{achievement}", Uri.EscapeDataString(fields.Achievement ?? ""), StringComparison.OrdinalIgnoreCase)
            .Replace("{query}", Uri.EscapeDataString(fields.Query), StringComparison.OrdinalIgnoreCase)
            .Replace("{game}", Uri.EscapeDataString(fields.Game ?? ""), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>One URL per slug candidate. A template without a slug placeholder expands once.</summary>
    public static IReadOnlyList<string> CandidateUrls(string? template, LinkFields fields)
    {
        if (string.IsNullOrWhiteSpace(template))
            return [];

        var withoutUnderscore = template.Replace("{slug_underscore}", "", StringComparison.OrdinalIgnoreCase);
        var underscore = template.Contains("{slug_underscore}", StringComparison.OrdinalIgnoreCase);
        var hyphen = withoutUnderscore.Contains("{slug}", StringComparison.OrdinalIgnoreCase);
        if (!underscore && !hyphen)
            return AddUnique([], NormalizeUrl(Expand(template, fields)));

        var slugs = underscore && !hyphen ? SlugCandidates.Underscored(fields.Game) : SlugCandidates.Hyphenated(fields.Game);
        var urls = new List<string>();
        foreach (var item in slugs)
        {
            var asHyphen = item.Replace('_', '-');
            var asUnderscore = item.Replace('-', '_');
            AddUnique(urls, NormalizeUrl(Expand(template, fields, asHyphen, asUnderscore)));
        }

        return urls;
    }

    /// <summary>
    /// An exact per-game override wins. Otherwise a URL that already worked is tried before the candidates.
    /// </summary>
    public static IReadOnlyList<string> OrderUrls(string? remembered, IReadOnlyList<string> generated, string? overrideUrl)
    {
        if (!string.IsNullOrWhiteSpace(overrideUrl))
            return AddUnique([], NormalizeUrl(overrideUrl));

        var urls = new List<string>();
        AddUnique(urls, NormalizeUrl(remembered));
        foreach (var url in generated)
            AddUnique(urls, NormalizeUrl(url));
        return urls;
    }

    public static string NormalizeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return "";

        var text = url.Trim();
        var scheme = "";
        var rest = text;
        var split = text.IndexOf("://", StringComparison.Ordinal);
        if (split >= 0)
        {
            scheme = text[..(split + 3)];
            rest = text[(split + 3)..];
        }

        while (rest.Contains("//", StringComparison.Ordinal))
            rest = rest.Replace("//", "/", StringComparison.Ordinal);
        return scheme + rest;
    }

    public static string OverrideKey(string appId, string source) => appId + "|" + source;

    private static List<string> AddUnique(List<string> urls, string url)
    {
        if (url.Length > 0 && !urls.Contains(url, StringComparer.OrdinalIgnoreCase))
            urls.Add(url);
        return urls;
    }

    public static string TemplateFor(IEnumerable<string>? lines, string id)
    {
        if (lines != null)
        {
            foreach (var line in lines)
            {
                var split = line.IndexOf('=');
                if (split <= 0)
                    continue;
                if (line[..split].Trim().Equals(id, StringComparison.OrdinalIgnoreCase))
                    return line[(split + 1)..].Trim();
            }
        }

        foreach (var pair in Defaults)
        {
            if (pair.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                return pair.Template;
        }

        return "";
    }

    public static string Resolve(IEnumerable<string>? lines, IReadOnlyDictionary<string, string>? overrides, string appId, string id, LinkFields fields)
    {
        var key = OverrideKey(appId, id);
        if (overrides != null && overrides.TryGetValue(key, out var exact) && !string.IsNullOrWhiteSpace(exact))
            return NormalizeUrl(exact);
        return NormalizeUrl(Expand(TemplateFor(lines, id), fields));
    }
}
