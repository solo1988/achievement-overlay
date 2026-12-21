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

    /// <summary>Source id to the URL that last returned a real page. Tried first on the next refresh.</summary>
    public Dictionary<string, string> ResolvedUrls { get; set; } = new(StringComparer.OrdinalIgnoreCase);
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
            var document = JsonSerializer.Deserialize<UsefulDocument>(File.ReadAllText(path), Json) ?? new UsefulDocument();
            document.ResolvedUrls ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            return document;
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
        CancellationToken cancellationToken = default,
        TimeSpan? pause = null,
        IWebViewHtmlFetcher? webView = null,
        bool useWebViewFallback = true,
        bool useJinaReaderFallback = true)
    {
        var document = UsefulStore.Load(root, appId);
        using var http = handler == null
            ? new HttpClient(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
            : new HttpClient(handler);
        http.Timeout = TimeSpan.FromSeconds(30);
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");

        var wait = pause ?? Gap;
        document.ResolvedUrls ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var master = await FirstPage(http, templates, overrides, document, appId, LinkTemplates.MapMaster, fields, firecrawlKey, webView, useWebViewFallback, useJinaReaderFallback, cancellationToken);
        if (master.Html != null)
            document.MapMaster = UsefulSources.ParseMapMaster(master.Html).ToList();

        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken);
        var previousMaps = document.MapGenie
            .Where(card => card.Url.Contains("/maps/", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var genie = await FirstPage(http, templates, overrides, document, appId, LinkTemplates.MapGenie, fields, firecrawlKey, webView, useWebViewFallback, useJinaReaderFallback, cancellationToken);
        document.MapGenieChallenged = genie.Challenged;
        var parsedMaps = UsefulSources.ParseMapGenie(genie.Html ?? "", UsefulSources.MapGenieSlug(genie.Url), genie.Url).ToList();
        if (parsedMaps.Count > 0)
            document.MapGenie = parsedMaps;
        else if (previousMaps.Count > 0)
            document.MapGenie = previousMaps;
        else if (genie.Url.Length > 0)
            document.MapGenie = [new MapCard { Title = "MapGenie", Url = genie.Url }];
        else
            document.MapGenie = [];

        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken);
        var pyx = await FirstPage(http, templates, overrides, document, appId, LinkTemplates.PowerPyx, fields, firecrawlKey, webView, useWebViewFallback, useJinaReaderFallback, cancellationToken);
        var guides = new List<GuideCard>();
        if (pyx.Html != null)
            guides.AddRange(UsefulSources.ParsePowerPyx(pyx.Html, fields.Game));

        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken);
        var stop = await FirstPage(http, templates, overrides, document, appId, LinkTemplates.StopGame, fields, firecrawlKey, webView, useWebViewFallback, useJinaReaderFallback, cancellationToken);
        if (stop.Html != null)
            guides.AddRange(UsefulSources.ParseStopGame(stop.Html));
        if (stop.Url.Length > 0 && guides.All(card => !string.Equals(card.Url, stop.Url, StringComparison.OrdinalIgnoreCase)))
            guides.Add(new GuideCard { Title = "StopGame", Url = stop.Url, Source = LinkTemplates.StopGame });

        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken);
        var play = await FirstPage(http, templates, overrides, document, appId, LinkTemplates.Playground, fields, firecrawlKey, webView, useWebViewFallback, useJinaReaderFallback, cancellationToken);
        if (play.Url.Length > 0)
        {
            guides.Add(new GuideCard { Title = "Playground", Url = play.Url, Source = LinkTemplates.Playground });
            if (play.Url.TrimEnd('/').EndsWith("/guide", StringComparison.OrdinalIgnoreCase))
                guides.Add(new GuideCard { Title = "Playground — прохождение", Url = play.Url.TrimEnd('/') + "/walkthrough", Source = LinkTemplates.Playground });
        }

        if (play.Html != null)
            guides.AddRange(UsefulSources.ParseGuideLinks(play.Html, LinkTemplates.Playground, "playground.ru"));
        document.Guides = guides;

        if (document.Hltb == null)
        {
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, cancellationToken);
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

    private static async Task<(string Url, string? Html, bool Challenged)> FirstPage(
        HttpClient http,
        IEnumerable<string>? templates,
        IReadOnlyDictionary<string, string>? overrides,
        UsefulDocument document,
        string appId,
        string source,
        LinkFields fields,
        string? firecrawlKey,
        IWebViewHtmlFetcher? webView,
        bool useWebViewFallback,
        bool useJinaReaderFallback,
        CancellationToken cancellationToken)
    {
        var template = LinkTemplates.TemplateFor(templates, source);
        var slugSources = source is LinkTemplates.MapGenie or LinkTemplates.MapMaster or LinkTemplates.StopGame or LinkTemplates.Playground;
        overrides ??= new Dictionary<string, string>();
        var key = LinkTemplates.OverrideKey(appId, source);
        var hasOverride = overrides.TryGetValue(key, out var pinned) && !string.IsNullOrWhiteSpace(pinned);
        document.ResolvedUrls.TryGetValue(source, out var remembered);
        var urls = LinkTemplates.OrderUrls(
            hasOverride ? null : remembered,
            hasOverride || !slugSources ? [] : LinkTemplates.CandidateUrls(template, fields),
            hasOverride ? pinned : null);
        if (!hasOverride && !slugSources)
            urls = LinkTemplates.OrderUrls(null, [LinkTemplates.Resolve(templates, overrides, appId, source, fields)], null);

        string chosen = urls.Count > 0 ? urls[0] : "";
        var challenged = false;
        foreach (var url in urls)
        {
            var (status, body, finalUrl, sawChallenge) = await Fetch(http, url, source, firecrawlKey, webView, useWebViewFallback, useJinaReaderFallback, cancellationToken);
            challenged |= sawChallenge;
            if (status is < 200 or >= 300 || string.IsNullOrEmpty(body) || UsefulSources.IsClientChallenge(body))
                continue;
            document.ResolvedUrls[source] = finalUrl;
            return (finalUrl, body, challenged);
        }

        return (chosen, null, challenged);
    }

    private static async Task<(int Status, string? Body, string FinalUrl, bool Challenged)> Fetch(
        HttpClient http,
        string url,
        string source,
        string? firecrawlKey,
        IWebViewHtmlFetcher? webView,
        bool useWebViewFallback,
        bool useJinaReaderFallback,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url))
            return (0, null, url, false);

        int status;
        string? body;
        string finalUrl;
        bool challenged;
        try
        {
            using var response = await http.GetAsync(url, cancellationToken);
            body = await response.Content.ReadAsStringAsync(cancellationToken);
            status = (int)response.StatusCode;
            finalUrl = response.RequestMessage?.RequestUri?.ToString() ?? url;
            challenged = IsChallenge(body);
            if (source == LinkTemplates.MapGenie)
                Logger.Info($"MapGenie {url}: HTTP {status}, challenge={challenged}");
            if (status is >= 200 and < 300 && !challenged)
                return (status, body, finalUrl, false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Useful GET {url}: {ex.Message}");
            return (0, null, url, false);
        }

        if (!challenged)
            return (status, null, finalUrl, false);

        if (useWebViewFallback && webView != null)
        {
            try
            {
                var rendered = await webView.FetchAsync(url, cancellationToken);
                var webOk = rendered != null && !IsChallenge(rendered.Value.Html);
                if (source == LinkTemplates.MapGenie)
                    Logger.Info($"MapGenie {url}: WebView2 {(webOk ? "succeeded" : "failed")}");
                if (webOk)
                {
                    var webHtml = rendered!.Value.Html;
                    var webUrl = rendered.Value.FinalUrl;
                    if (source == LinkTemplates.MapGenie
                        && useJinaReaderFallback
                        && UsefulSources.ParseMapGenie(webHtml, UsefulSources.MapGenieSlug(webUrl), webUrl).Count == 0)
                    {
                        Logger.Info($"MapGenie {url}: WebView2 returned no maps, trying r.jina.ai");
                        var rescued = await ReadJina(http, url, cancellationToken);
                        if (rescued != null
                            && !IsChallenge(rescued)
                            && UsefulSources.ParseMapGenie(rescued, UsefulSources.MapGenieSlug(url), url).Count > 0)
                        {
                            Logger.Info($"MapGenie {url}: r.jina.ai safety net succeeded length={rescued.Length}");
                            return (200, rescued, url, true);
                        }

                        Logger.Info($"MapGenie {url}: r.jina.ai safety net failed");
                    }

                    return (200, webHtml, webUrl, true);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                Logger.Warn($"MapGenie {url}: WebView2 failed: {ex.Message}");
            }
        }
        else if (source == LinkTemplates.MapGenie)
        {
            Logger.Info($"MapGenie {url}: WebView2 skipped");
        }

        if (useJinaReaderFallback)
        {
            var jina = await ReadJina(http, url, cancellationToken);
            var jinaOk = jina != null && !IsChallenge(jina);
            if (source == LinkTemplates.MapGenie)
                Logger.Info($"MapGenie {url}: r.jina.ai {(jinaOk ? "succeeded" : "failed")} length={jina?.Length ?? 0}");
            if (jinaOk)
                return (200, jina, url, true);
        }
        else if (source == LinkTemplates.MapGenie)
        {
            Logger.Info($"MapGenie {url}: r.jina.ai skipped");
        }

        if (string.IsNullOrWhiteSpace(firecrawlKey))
            return (status, null, url, true);

        var scraped = await Firecrawl(http, url, firecrawlKey, cancellationToken);
        var fireOk = !string.IsNullOrEmpty(scraped) && !IsChallenge(scraped);
        if (source == LinkTemplates.MapGenie)
            Logger.Info($"MapGenie {url}: Firecrawl {(fireOk ? "succeeded" : "failed")}");
        return fireOk ? (200, scraped, url, true) : (status, null, url, true);
    }

    private static async Task<string?> ReadJina(HttpClient http, string url, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://r.jina.ai/" + url);
            request.Headers.TryAddWithoutValidation("X-Return-Format", "html");
            using var response = await http.SendAsync(request, cancellationToken);
            var html = await response.Content.ReadAsStringAsync(cancellationToken);
            var status = (int)response.StatusCode;
            Logger.Info($"r.jina.ai {url}: HTTP {status}, length={html.Length}");
            if (status is < 200 or >= 300 || IsChallenge(html))
                return null;
            return html;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"r.jina.ai {url}: {ex.Message}");
            return null;
        }
    }

    private static bool IsChallenge(string? html)
        => UsefulSources.IsClientChallenge(html) || (!string.IsNullOrEmpty(html) && html.Contains("Just a moment", StringComparison.OrdinalIgnoreCase));

    private static async Task<string?> Firecrawl(HttpClient http, string url, string firecrawlKey, CancellationToken cancellationToken)
    {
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
