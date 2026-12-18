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
        (PsnProfiles, "https://psnprofiles.com/search/guides?q={query}"),
        (Playground, "https://www.playground.ru/{slug_underscore}/guide"),
        (StopGame, "https://stopgame.ru/game/{slug_underscore}/solutions")
    ];

    public static IReadOnlyList<string> DefaultLines()
        => Defaults.Select(pair => pair.Id + "=" + pair.Template).ToList();

    public static string Expand(string? template, LinkFields fields)
    {
        if (string.IsNullOrEmpty(template))
            return "";

        return template
            .Replace("{slug_underscore}", Uri.EscapeDataString(fields.SlugUnderscore), StringComparison.OrdinalIgnoreCase)
            .Replace("{slug}", Uri.EscapeDataString(fields.Slug), StringComparison.OrdinalIgnoreCase)
            .Replace("{appid}", Uri.EscapeDataString(fields.AppId ?? ""), StringComparison.OrdinalIgnoreCase)
            .Replace("{achievement}", Uri.EscapeDataString(fields.Achievement ?? ""), StringComparison.OrdinalIgnoreCase)
            .Replace("{query}", Uri.EscapeDataString(fields.Query), StringComparison.OrdinalIgnoreCase)
            .Replace("{game}", Uri.EscapeDataString(fields.Game ?? ""), StringComparison.OrdinalIgnoreCase);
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
        var key = appId + "|" + id;
        if (overrides != null && overrides.TryGetValue(key, out var exact) && !string.IsNullOrWhiteSpace(exact))
            return exact.Trim();
        return Expand(TemplateFor(lines, id), fields);
    }
}
