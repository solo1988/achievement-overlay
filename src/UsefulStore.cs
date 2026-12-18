using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace AchievementOverlay;

public sealed class UsefulDocument
{
    public List<MapCard> MapGenie { get; set; } = new();
    public List<MapCard> MapMaster { get; set; } = new();
    public List<GuideCard> Guides { get; set; } = new();
    public HltbTimes? Hltb { get; set; }
    public bool MapGenieChallenged { get; set; }
}

public static class UsefulStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string FileFor(string root, string appId) => Path.Combine(root, appId + ".json");

    public static UsefulDocument Load(string root, string appId)
    {
        var path = FileFor(root, appId);
        if (!File.Exists(path))
            return new UsefulDocument();
        try
        {
            return JsonSerializer.Deserialize<UsefulDocument>(File.ReadAllText(path), Json) ?? new UsefulDocument();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new UsefulDocument();
        }
    }

    public static void Save(string root, string appId, UsefulDocument document)
    {
        Directory.CreateDirectory(root);
        var path = FileFor(root, appId);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(document, Json));
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>
/// Manual collection for maps, guides and HLTB. Stratege is not touched. Requests are one at a time.
/// </summary>
public static class UsefulCollector
{
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(2);

    public static async Task<UsefulDocument> CollectAsync(
        string root,
        string appId,
        LinkFields fields,
        IEnumerable<string>? templates,
        IReadOnlyDictionary<string, string>? overrides,
        string? firecrawlKey,
        HttpMessageHandler? handler = null,
        CancellationToken cancellationToken = default)
    {
        var document = UsefulStore.Load(root, appId);
        using var http = handler == null
            ? new HttpClient(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
            : new HttpClient(handler);
        http.Timeout = TimeSpan.FromSeconds(30);
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");

        string Url(string id) => LinkTemplates.Resolve(templates, overrides, appId, id, fields);

        var masterHtml = await GetHtml(http, Url(LinkTemplates.MapMaster), firecrawlKey, cancellationToken);
        if (masterHtml != null)
            document.MapMaster = UsefulSources.ParseMapMaster(masterHtml).ToList();
        await Task.Delay(Gap, cancellationToken);

        var genieHtml = await GetHtml(http, Url(LinkTemplates.MapGenie), firecrawlKey, cancellationToken);
        document.MapGenieChallenged = UsefulSources.IsClientChallenge(genieHtml);
        document.MapGenie = UsefulSources.ParseMapGenie(genieHtml ?? "").ToList();
        if (document.MapGenie.Count == 0)
        {
            document.MapGenie.Add(new MapCard { Title = "MapGenie", Url = Url(LinkTemplates.MapGenie) });
        }

        await Task.Delay(Gap, cancellationToken);
        var pyx = await GetHtml(http, Url(LinkTemplates.PowerPyx), firecrawlKey, cancellationToken);
        var guides = new List<GuideCard>();
        if (pyx != null)
            guides.AddRange(UsefulSources.ParsePowerPyx(pyx, fields.Game));
        await Task.Delay(Gap, cancellationToken);
        var stop = await GetHtml(http, Url(LinkTemplates.StopGame), firecrawlKey, cancellationToken);
        if (stop != null)
            guides.AddRange(UsefulSources.ParseStopGame(stop));

        var psnUrl = Url(LinkTemplates.PsnProfiles);
        var psnHtml = await GetHtml(http, psnUrl, firecrawlKey, cancellationToken);
        var psn = new List<GuideCard> { new() { Title = "PSNProfiles", Url = psnUrl, Source = LinkTemplates.PsnProfiles } };
        if (psnHtml != null)
            psn.AddRange(UsefulSources.ParseGuideLinks(psnHtml, LinkTemplates.PsnProfiles, "psnprofiles.com"));
        await Task.Delay(Gap, cancellationToken);

        var playUrl = Url(LinkTemplates.Playground);
        var playHtml = await GetHtml(http, playUrl, firecrawlKey, cancellationToken);
        var play = new List<GuideCard>
        {
            new() { Title = "Playground", Url = playUrl, Source = LinkTemplates.Playground }
        };
        if (playUrl.TrimEnd('/').EndsWith("/guide", StringComparison.OrdinalIgnoreCase))
            play.Add(new GuideCard { Title = "Playground — прохождение", Url = playUrl.TrimEnd('/') + "/walkthrough", Source = LinkTemplates.Playground });
        if (playHtml != null)
            play.AddRange(UsefulSources.ParseGuideLinks(playHtml, LinkTemplates.Playground, "playground.ru"));

        guides.InsertRange(0, psn);
        guides.InsertRange(psn.Count, play);
        document.Guides = guides;

        if (document.Hltb == null)
        {
            await Task.Delay(Gap, cancellationToken);
            document.Hltb = await TryHltb(http, fields.Game, firecrawlKey, cancellationToken);
        }

        await CacheImages(http, root, appId, document, cancellationToken);
        UsefulStore.Save(root, appId, document);
        return document;
    }

    private static async Task CacheImages(HttpClient http, string root, string appId, UsefulDocument document, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(root, "images", appId);
        foreach (var card in document.MapMaster.Concat(document.MapGenie))
        {
            if (string.IsNullOrWhiteSpace(card.ImageUrl) || !string.IsNullOrEmpty(card.LocalImage))
                continue;
            try
            {
                var bytes = await http.GetByteArrayAsync(card.ImageUrl, cancellationToken);
                if (bytes.Length == 0)
                    continue;
                Directory.CreateDirectory(folder);
                var ext = Path.GetExtension(new Uri(card.ImageUrl).AbsolutePath);
                if (string.IsNullOrEmpty(ext) || ext.Length > 5)
                    ext = ".img";
                var path = Path.Combine(folder, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(card.ImageUrl)))[..16] + ext);
                await File.WriteAllBytesAsync(path, bytes, cancellationToken);
                card.LocalImage = path;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or UriFormatException)
            {
                Logger.Warn($"Useful image: {ex.Message}");
            }
        }
    }

    private static async Task<HltbTimes?> TryHltb(HttpClient http, string game, string? firecrawlKey, CancellationToken cancellationToken)
    {
        try
        {
            var init = await GetHtml(http, "https://howlongtobeat.com/api/search/site/init", firecrawlKey, cancellationToken);
            if (string.IsNullOrEmpty(init) || UsefulSources.IsClientChallenge(init))
                return null;
            var (token, key, value) = UsefulSources.ParseHltbInit(init);
            var body = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["searchType"] = "games",
                ["searchTerms"] = game.Split(' ', StringSplitOptions.RemoveEmptyEntries),
                ["searchPage"] = 1,
                ["size"] = 5,
                ["searchOptions"] = new { games = new { userId = 0, platform = "", sortCategory = "popular", rangeCategory = "main", rangeTime = new { min = 0, max = 0 }, gameplay = new { perspective = "", flow = "", genre = "" }, modifier = "" } },
                [key] = value
            });
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://howlongtobeat.com/api/search/site")
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
            };
            if (token.Length > 0)
                request.Headers.TryAddWithoutValidation("x-auth-token", token);
            var response = await http.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (UsefulSources.IsClientChallenge(json))
            {
                var scraped = await GetHtml(http, "https://howlongtobeat.com/?q=" + Uri.EscapeDataString(game), firecrawlKey, cancellationToken);
                return string.IsNullOrEmpty(scraped) ? null : UsefulSources.ParseHltb(scraped, game);
            }

            return UsefulSources.ParseHltb(json, game);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private static async Task<string?> GetHtml(HttpClient http, string url, string? firecrawlKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        try
        {
            var html = await http.GetStringAsync(url, cancellationToken);
            if (!UsefulSources.IsClientChallenge(html) && !html.Contains("Just a moment", StringComparison.OrdinalIgnoreCase))
                return html;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Useful GET {url}: {ex.Message}");
        }

        if (string.IsNullOrWhiteSpace(firecrawlKey))
            return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.firecrawl.dev/v1/scrape")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { url, formats = new[] { "html" } }), System.Text.Encoding.UTF8, "application/json")
            };
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + firecrawlKey);
            var response = await http.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("html", out var html))
                return html.GetString();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Logger.Warn($"Firecrawl {url}: {ex.Message}");
        }

        return null;
    }
}
