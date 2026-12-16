namespace AchievementOverlay;

/// <summary>
/// Where tips are looked up. An older config has none of these keys and receives
/// <see cref="DefaultPlatforms"/> and <see cref="DefaultTemplates"/>. A key the user saved, even
/// as an empty list, is kept.
/// </summary>
public sealed class StrategeSources
{
    public static readonly IReadOnlyList<string> DefaultPlatforms = ["ps5", "pc", "w10", "ps4"];

    /// <summary>
    /// List templates have no <c>{trophy}</c>. The one that has it is the tip page used when a
    /// trophy was not in the list. Tabs and <c>page=</c> links are read off a page that was fetched,
    /// so they are not a template.
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultTemplates =
    [
        "https://stratege.ru/{platform}/games/{game}/trophies/spisok?nax=1&sort=1",
        "https://stratege.ru/{platform}/games/{game}/trophies",
        "https://stratege.ru/{platform}/trophies/{game}/spisok/{trophy}?nax=1&sort_helps=3"
    ];

    public IReadOnlyList<string> Platforms { get; init; } = DefaultPlatforms;

    public IReadOnlyList<string> Templates { get; init; } = DefaultTemplates;

    public IReadOnlyDictionary<string, string> GameUrls { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public static StrategeSources Default { get; } = new();

    public static StrategeSources From(SettingsData settings)
    {
        return new StrategeSources
        {
            Platforms = settings.StrategePlatforms ?? DefaultPlatforms.ToList(),
            Templates = settings.StrategeListTemplates ?? DefaultTemplates.ToList(),
            GameUrls = settings.StrategeGameUrls ?? new Dictionary<string, string>(StringComparer.Ordinal)
        };
    }

    public IReadOnlyList<string> ListTemplates =>
        Templates.Where(template => !IsTipTemplate(template)).ToList();

    public string TipTemplate =>
        Templates.FirstOrDefault(IsTipTemplate) ?? DefaultTemplates.First(IsTipTemplate);

    public string? OverrideFor(string appId)
    {
        if (GameUrls.TryGetValue(appId, out var url) && !string.IsNullOrWhiteSpace(url))
            return url.Trim();
        return null;
    }

    public static bool IsTipTemplate(string template)
        => template.Contains("{trophy}", StringComparison.OrdinalIgnoreCase);

    public static string Expand(string template, string platform, string game, string? trophy = null)
    {
        var url = template
            .Replace("{platform}", platform, StringComparison.Ordinal)
            .Replace("{game}", game, StringComparison.Ordinal);
        if (trophy != null)
            url = url.Replace("{trophy}", trophy, StringComparison.Ordinal);
        return url;
    }

    /// <summary>Adds the tip-page query when the address does not already carry it.</summary>
    public static string TipRequest(string url)
    {
        if (url.Contains("sort_helps=", StringComparison.OrdinalIgnoreCase))
            return url;
        return url + (url.Contains('?') ? "&" : "?") + "nax=1&sort_helps=3";
    }

    /// <summary>The platform and game slug written in a pasted list address.</summary>
    public static bool TryReadGameUrl(string url, out string platform, out string game)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            url,
            @"stratege\.ru/(?<platform>[^/]+)/(?:games|trophies)/(?<game>[^/?#]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            platform = "";
            game = "";
            return false;
        }

        platform = match.Groups["platform"].Value;
        game = match.Groups["game"].Value;
        return platform.Length > 0 && game.Length > 0;
    }
}
