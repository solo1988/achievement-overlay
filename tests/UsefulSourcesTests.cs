using System.IO;
using System.Net.Http;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class LinkTemplateTests
{
    [Fact]
    public void Expand_FillsSlugQueryAndAppId()
    {
        var fields = new LinkFields("Elden Ring", "1245620", "Age of the Stars");
        Assert.Equal("elden_ring", fields.SlugUnderscore);
        Assert.Equal("elden-ring", fields.Slug);
        Assert.Equal(
            "https://mapgenie.io/elden-ring",
            LinkTemplates.Expand("https://mapgenie.io/{slug}", fields));
        Assert.Equal(
            "https://stopgame.ru/game/elden_ring/solutions",
            LinkTemplates.Expand("https://stopgame.ru/game/{slug_underscore}/solutions", fields));
        Assert.Contains("1245620", LinkTemplates.Expand(LinkTemplates.TemplateFor(null, LinkTemplates.SteamGuides), fields));
        Assert.Contains(Uri.EscapeDataString("Elden Ring Age of the Stars"), LinkTemplates.Expand("https://example/?q={query}", fields));
    }

    [Fact]
    public void YouTubeAndSteamGuides_UseSavedTemplatesAndOverrides()
    {
        var templates = new[]
        {
            "youtube=https://videos.example/search?q={game}%20{achievement}",
            "steam=https://guides.example/{appid}"
        };
        var overrides = new Dictionary<string, string> { ["220|youtube"] = "https://videos.example/half-life" };

        Assert.Equal("https://videos.example/half-life", AchievementLinks.YouTube("Half-Life 2", "City 17", templates, overrides, "220"));
        Assert.Equal(
            "https://videos.example/search?q=Half-Life%202%20City%2017",
            AchievementLinks.YouTube("Half-Life 2", "City 17", templates, overrides, "10"));
        Assert.Equal("https://guides.example/220", AchievementLinks.SteamGuides("220", templates, overrides));
        Assert.Contains("achievement", AchievementLinks.YouTube("Half-Life 2", "City 17"));
    }

    [Fact]
    public void OpeningFilter_RemembersTheLastChoice()
    {
        Assert.Equal(PanelFilter.Obtained, PanelNavigator.OpeningFilter("Obtained", "All"));
        Assert.Equal(PanelFilter.All, PanelNavigator.OpeningFilter("Remember", "All"));
        Assert.Equal(PanelFilter.NotObtained, PanelNavigator.OpeningFilter("Remember", "nope"));
        Assert.Equal(PanelFilter.NotObtained, PanelNavigator.OpeningFilter(null, null));
    }

    [Fact]
    public void Resolve_PrefersThePerGameOverride()
    {
        var fields = new LinkFields("Game", "10", "");
        var url = LinkTemplates.Resolve(
            LinkTemplates.DefaultLines(),
            new Dictionary<string, string> { ["10|mapgenie"] = "https://example/custom" },
            "10",
            LinkTemplates.MapGenie,
            fields);
        Assert.Equal("https://example/custom", url);
    }

    [Fact]
    public void SlugCandidates_StripTheSubtitleEditionAndArticle()
    {
        var beach = SlugCandidates.Hyphenated("DEATH STRANDING 2: ON THE BEACH");
        Assert.Equal("death-stranding-2-on-the-beach", beach[0]);
        Assert.Contains("death-stranding-2", beach);
        Assert.Equal(beach.Distinct(StringComparer.OrdinalIgnoreCase).Count(), beach.Count);

        var underscored = SlugCandidates.Underscored("DEATH STRANDING 2: ON THE BEACH");
        Assert.Equal("death_stranding_2_on_the_beach", underscored[0]);
        Assert.Contains("death_stranding_2", underscored);

        var witcher = SlugCandidates.Hyphenated("The Witcher 3: Wild Hunt");
        Assert.Equal("the-witcher-3-wild-hunt", witcher[0]);
        Assert.Contains("the-witcher-3", witcher);
        Assert.Contains("witcher-3", witcher);

        var remaster = SlugCandidates.Hyphenated("The Last of Us Remastered");
        Assert.Equal("the-last-of-us-remastered", remaster[0]);
        Assert.Contains("the-last-of-us", remaster);
        Assert.Contains("last-of-us", remaster);

        var cut = SlugCandidates.Hyphenated("Death Stranding Director's Cut");
        Assert.Contains("death-stranding", cut);
        Assert.DoesNotContain("death-stranding-director-s-cut", cut.Skip(1));
    }

    [Fact]
    public void OrderUrls_PrefersOverrideThenRememberedThenCandidates()
    {
        var generated = new[]
        {
            "https://mapgenie.io/death-stranding-2-on-the-beach",
            "https://mapgenie.io/death-stranding-2"
        };
        Assert.Equal(
            new[] { "https://mapgenie.io/pinned" },
            LinkTemplates.OrderUrls("https://mapgenie.io/death-stranding-2", generated, " https://mapgenie.io//pinned "));
        Assert.Equal(
            new[] { "https://mapgenie.io/death-stranding-2", "https://mapgenie.io/death-stranding-2-on-the-beach" },
            LinkTemplates.OrderUrls("https://mapgenie.io/death-stranding-2", generated, null));
    }

    [Fact]
    public void Defaults_OmitPsnprofiles_AndAnOldLineStillLoads()
    {
        Assert.DoesNotContain(LinkTemplates.DefaultLines(), line => line.StartsWith("psnprofiles=", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(LinkTemplates.GuideSources, source => source == LinkTemplates.PsnProfiles);
        var lines = new[] { "psnprofiles=https://psnprofiles.com/search/guides?q={query}", "mapgenie=https://mapgenie.io/{slug}" };
        Assert.StartsWith("https://psnprofiles.com/", LinkTemplates.TemplateFor(lines, LinkTemplates.PsnProfiles));
        var settings = System.Text.Json.JsonSerializer.Deserialize<SettingsData>("""
            {"linkTemplates":["psnprofiles=https://psnprofiles.com/search/guides?q={query}"],"usefulGameUrls":{"220|mapgenie":"https://mapgenie.io/death-stranding-2"}}
            """);
        Assert.NotNull(settings);
        Assert.Single(settings.LinkTemplates!);
        Assert.Equal("https://mapgenie.io/death-stranding-2", settings.UsefulGameUrls!["220|mapgenie"]);
    }

    [Fact]
    public async Task Collect_RemembersTheSlugThatReturnedAPage_AndOverrideSkipsTheSearch()
    {
        var root = Path.Combine(Path.GetTempPath(), "useful-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var fields = new LinkFields("DEATH STRANDING 2: ON THE BEACH", "220", "");
            var search = new RecordingHandler();
            var found = await UsefulCollector.CollectAsync(root, "220", fields, null, null, null, search, pause: TimeSpan.Zero);
            Assert.Contains(search.Urls, url => url.Contains("death-stranding-2-on-the-beach", StringComparison.Ordinal));
            Assert.Equal("https://mapgenie.io/death-stranding-2", found.ResolvedUrls[LinkTemplates.MapGenie]);
            Assert.Contains(found.MapGenie, card => card.Title == "Mexico");

            var again = new RecordingHandler();
            await UsefulCollector.CollectAsync(root, "220", fields, null, null, null, again, pause: TimeSpan.Zero);
            Assert.DoesNotContain(again.Urls, url => url.Contains("mapgenie.io", StringComparison.OrdinalIgnoreCase) && url.Contains("on-the-beach", StringComparison.Ordinal));

            var pinned = new RecordingHandler();
            var overrides = new Dictionary<string, string> { ["220|mapgenie"] = "https://maps.example/pinned" };
            var forced = await UsefulCollector.CollectAsync(root, "220", fields, null, overrides, null, pinned, pause: TimeSpan.Zero);
            Assert.Contains(pinned.Urls, url => url.Contains("maps.example/pinned", StringComparison.Ordinal));
            Assert.DoesNotContain(pinned.Urls, url => url.Contains("mapgenie.io", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("https://maps.example/pinned", forced.ResolvedUrls[LinkTemplates.MapGenie]);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void SourceLogos_DrawForEveryUsefulTile()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                foreach (var source in LinkTemplates.EditableSources)
                {
                    if (SourceLogos.For(source) == null)
                        throw new InvalidOperationException(source);
                }

                if (SourceLogos.For(LinkTemplates.PsnProfiles) != null)
                    throw new InvalidOperationException("psn");
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            throw error;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? "";
            Urls.Add(url);
            if (url.Contains("maps.example/pinned", StringComparison.Ordinal))
                return Page("""<a class="card game-item" href="/pinned/maps/mexico"><h4 class="card-title">Mexico</h4></a>""");
            if (url.Contains("mapgenie.io/death-stranding-2", StringComparison.Ordinal)
                && !url.Contains("on-the-beach", StringComparison.Ordinal))
                return Page("""<a class="card game-item" href="/death-stranding-2/maps/mexico"><h4 class="card-title">Mexico</h4></a>""");
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
            {
                Content = new StringContent("missing")
            });
        }

        private static Task<HttpResponseMessage> Page(string html)
            => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(html) });
    }
}

public class MapGenieParseTests
{
    [Fact]
    public void IsClientChallenge_RecognizesFastlyMarkersWithoutTheChallengeTitle()
    {
        Assert.True(UsefulSources.IsClientChallenge("<html><script src=\"/_fs-ch-1T1wmsGaOgGaSxcX/script.js\"></script></html>"));
        Assert.True(UsefulSources.IsClientChallenge("<form id=\"fst-post-back\"></form>"));
        Assert.True(UsefulSources.IsClientChallenge("<div class=\"js-challenge\"></div>"));
        Assert.False(UsefulSources.IsClientChallenge("<html><body>Vale Sangora</body></html>"));
    }

    [Fact]
    public async Task Collect_AsksJinaWhenWebViewReturnsAStubWithNoMaps()
    {
        var root = Path.Combine(Path.GetTempPath(), "stub-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var fields = new LinkFields("The Blood of Dawnwalker", "9001", "");
            var handler = new StubThenJinaHandler();
            var web = new StubWebView();
            var found = await UsefulCollector.CollectAsync(
                root,
                "9001",
                fields,
                null,
                null,
                null,
                handler,
                pause: TimeSpan.Zero,
                webView: web,
                useWebViewFallback: true,
                useJinaReaderFallback: true);
            Assert.True(web.Calls > 0);
            Assert.Contains(handler.Urls, url => url.StartsWith("https://r.jina.ai/https://mapgenie.io/the-blood-of-dawnwalker", StringComparison.Ordinal));
            Assert.Contains(found.MapGenie, card => card.Title == "Vale Sangora");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private sealed class StubWebView : IWebViewHtmlFetcher
    {
        public int Calls { get; private set; }

        public Task<(string FinalUrl, string Html)?> FetchAsync(string url, CancellationToken cancellationToken = default)
        {
            Calls++;
            var stub = "<html><body>" + new string('x', 4100) + "</body></html>";
            return Task.FromResult<(string, string)?>((url, stub));
        }
    }

    private sealed class StubThenJinaHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? "";
            Urls.Add(url);
            if (url.StartsWith("https://r.jina.ai/", StringComparison.OrdinalIgnoreCase))
            {
                const string html = """<a class="card h-100 game-item" href="https://mapgenie.io/the-blood-of-dawnwalker/maps/vale-sangora"><h4 class="card-title">Vale Sangora</h4></a>""";
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(html) });
            }

            if (url.Contains("mapgenie.io", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("<html>Client Challenge</html>")
                });
            }

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { Content = new StringContent("missing") });
        }
    }

    [Fact]
    public void ParseMapGenie_DropsRelatedGamesAndBuildsASingleMapPage()
    {
        var html = """
            <a class="card game-item" href="https://mapgenie.io/death-stranding-2/maps/australia"><h4 class="card-title">Australia</h4></a>
            <a class="card game-item" href="https://mapgenie.io/death-stranding/maps/world"><h4 class="card-title">Death Stranding</h4></a>
            """;
        var maps = UsefulSources.ParseMapGenie(html, "death-stranding-2");
        Assert.Single(maps);
        Assert.Equal("Australia", maps[0].Title);

        var redirected = """
            <html><head>
            <title>Mexico Interactive Map | Map Genie</title>
            <meta property="og:title" content="Mexico Interactive Map | Map Genie" />
            <meta property="og:image" content="https://media.mapgenie.io/mexico.jpg" />
            </head></html>
            """;
        var single = UsefulSources.ParseMapGenie(redirected, "hades", "https://mapgenie.io/hades/maps/mexico");
        Assert.Single(single);
        Assert.Equal("Mexico", single[0].Title);
        Assert.Equal("https://mapgenie.io/hades/maps/mexico", single[0].Url);
        Assert.Equal("https://media.mapgenie.io/mexico.jpg", single[0].ImageUrl);
    }

    [Fact]
    public async Task Collect_UsesWebViewThenFirecrawl_AndKeepsCachedMaps()
    {
        var root = Path.Combine(Path.GetTempPath(), "genie-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var fields = new LinkFields("Hades", "1145360", "");
            var challenge = new ChallengeHandler();
            var web = new FakeWebView();
            var viaWeb = await UsefulCollector.CollectAsync(
                root, "1145360", fields, null, null, null, challenge, pause: TimeSpan.Zero, webView: web, useWebViewFallback: true);
            Assert.True(web.Calls > 0);
            Assert.DoesNotContain(challenge.Urls, url => url.Contains("firecrawl", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(viaWeb.MapGenie, card => card.Title == "Mexico");
            Assert.True(viaWeb.MapGenieChallenged);

            var fireRoot = Path.Combine(root, "fire");
            Directory.CreateDirectory(fireRoot);
            var fire = new ChallengeHandler { FirecrawlHtml = MapHtml };
            var viaFire = await UsefulCollector.CollectAsync(
                fireRoot, "1145360", fields, null, null, "fc-key", fire, pause: TimeSpan.Zero, webView: web, useWebViewFallback: false);
            Assert.Contains(fire.Urls, url => url.Contains("firecrawl", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(viaFire.MapGenie, card => card.Title == "Mexico");

            var cached = new UsefulDocument
            {
                MapGenie = [new MapCard { Title = "Mexico", Url = "https://mapgenie.io/hades/maps/mexico" }]
            };
            UsefulStore.Save(root, "1145360", cached);
            var failed = new ChallengeHandler();
            var kept = await UsefulCollector.CollectAsync(
                root, "1145360", fields, null, null, null, failed, pause: TimeSpan.Zero, webView: null, useWebViewFallback: false);
            Assert.True(kept.MapGenieChallenged);
            Assert.Contains(kept.MapGenie, card => card.Title == "Mexico" && card.Url.Contains("/maps/", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Collect_FallsThroughAWebViewTimeoutToJina_AndSkipsJinaWhenDisabled()
    {
        var root = Path.Combine(Path.GetTempPath(), "jina-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var fields = new LinkFields("Death Stranding 2", "3280350", "");
            var handler = new JinaHandler();
            var web = new TimeoutWebView();
            var found = await UsefulCollector.CollectAsync(
                root,
                "3280350",
                fields,
                null,
                null,
                null,
                handler,
                pause: TimeSpan.Zero,
                webView: web,
                useWebViewFallback: true,
                useJinaReaderFallback: true);
            Assert.True(web.Calls > 0);
            Assert.True(handler.SawHtmlFormat);
            Assert.Contains(handler.Urls, url => url.StartsWith("https://r.jina.ai/https://mapgenie.io/death-stranding-2", StringComparison.Ordinal));
            Assert.True(found.MapGenieChallenged);
            Assert.Contains(found.MapGenie, card => card.Title == "Australia");
            Assert.DoesNotContain(found.MapGenie, card => card.Title == "Death Stranding");

            var fireRoot = Path.Combine(root, "fire");
            Directory.CreateDirectory(fireRoot);
            var fire = new JinaHandler { FirecrawlHtml = RelatedHtml };
            var skipped = await UsefulCollector.CollectAsync(
                fireRoot,
                "3280350",
                fields,
                null,
                null,
                "fc-key",
                fire,
                pause: TimeSpan.Zero,
                webView: web,
                useWebViewFallback: true,
                useJinaReaderFallback: false);
            Assert.DoesNotContain(fire.Urls, url => url.Contains("r.jina.ai", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(fire.Urls, url => url.Contains("firecrawl", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(skipped.MapGenie, card => card.Title == "Australia");
            Assert.True(skipped.MapGenieChallenged);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private const string RelatedHtml = """
        <a class="card game-item" href="https://mapgenie.io/death-stranding-2/maps/australia"><h4 class="card-title">Australia</h4></a>
        <a class="card game-item" href="https://mapgenie.io/death-stranding/maps/world"><h4 class="card-title">Death Stranding</h4></a>
        """;

    private sealed class TimeoutWebView : IWebViewHtmlFetcher
    {
        public int Calls { get; private set; }

        public Task<(string FinalUrl, string Html)?> FetchAsync(string url, CancellationToken cancellationToken = default)
        {
            Calls++;
            throw new TaskCanceledException("WebView2 timed out");
        }
    }

    private sealed class JinaHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();
        public bool SawHtmlFormat { get; private set; }
        public string? FirecrawlHtml { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? "";
            Urls.Add(url);
            if (url.StartsWith("https://r.jina.ai/", StringComparison.OrdinalIgnoreCase))
            {
                SawHtmlFormat = request.Headers.TryGetValues("X-Return-Format", out var values)
                    && values.Contains("html", StringComparer.OrdinalIgnoreCase);
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(RelatedHtml) });
            }

            if (url.Contains("firecrawl", StringComparison.OrdinalIgnoreCase) && FirecrawlHtml != null)
            {
                var json = "{\"data\":{\"html\":" + System.Text.Json.JsonSerializer.Serialize(FirecrawlHtml) + "}}";
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
            }

            if (url.Contains("mapgenie.io", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("<html>Client Challenge</html>")
                });
            }

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { Content = new StringContent("missing") });
        }
    }

    private const string MapHtml = """<a class="card game-item" href="/hades/maps/mexico"><h4 class="card-title">Mexico</h4></a>""";

    private sealed class FakeWebView : IWebViewHtmlFetcher
    {
        public int Calls { get; private set; }

        public Task<(string FinalUrl, string Html)?> FetchAsync(string url, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<(string, string)?>((url, MapHtml));
        }
    }

    private sealed class ChallengeHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();
        public string? FirecrawlHtml { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? "";
            Urls.Add(url);
            if (url.Contains("firecrawl", StringComparison.OrdinalIgnoreCase) && FirecrawlHtml != null)
            {
                var json = "{\"data\":{\"html\":" + System.Text.Json.JsonSerializer.Serialize(FirecrawlHtml) + "}}";
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
            }

            if (url.Contains("mapgenie.io", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("<html>Client Challenge</html>")
                });
            }

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { Content = new StringContent("missing") });
        }
    }
}

public class PlaytimeTests
{
    [Fact]
    public void Format_IsHoursMinutesSeconds()
    {
        Assert.Equal("0:07:32", PlaytimeFile.Format(452));
        Assert.Equal("12:05:33", PlaytimeFile.Format(12 * 3600 + 5 * 60 + 33));
        Assert.Equal("0:42:10", PlaytimeFile.Format(42 * 60 + 10));
    }

    [Fact]
    public void HeaderLabel_NamesThePlaytimeInTheUiLanguage()
    {
        var seconds = 7 * 3600UL + 56 * 60 + 7;
        using (UiText.OverrideLanguage("ru"))
            Assert.Equal("Время в игре: 7:56:07", PlaytimeFile.HeaderLabel(seconds));
        using (UiText.OverrideLanguage("en"))
            Assert.Equal("Playtime: 7:56:07", PlaytimeFile.HeaderLabel(seconds));
    }

    [Fact]
    public void Read_UsesTheLargestFile_AndAcceptsTheExtensionlessName()
    {
        var root = Path.Combine(Path.GetTempPath(), "play-" + Guid.NewGuid().ToString("N"));
        var other = Path.Combine(Path.GetTempPath(), "playb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "220"));
        Directory.CreateDirectory(Path.Combine(other, "220"));
        try
        {
            File.WriteAllText(Path.Combine(root, "220", "playtime.txt"), " 100 \n");
            File.WriteAllText(Path.Combine(other, "220", "playtime"), "250");
            Assert.Equal(250UL, PlaytimeFile.Read(new[] { root, other }, "220"));
            Assert.Null(PlaytimeFile.Read(new[] { root }, "missing"));
        }
        finally
        {
            Directory.Delete(root, true);
            Directory.Delete(other, true);
        }
    }

    [Fact]
    public void Read_SkipsAFileThatCannotBeOpened()
    {
        var root = Path.Combine(Path.GetTempPath(), "playlock-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "220");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "playtime.txt");
        File.WriteAllText(path, "15");
        try
        {
            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.Null(PlaytimeFile.Read(new[] { root }, "220"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}

public class UsefulParserTests
{
    [Fact]
    public void MapMaster_ReadsPublishedMapsFromTheInertiaPayload()
    {
        const string html = """
            <div id="app" data-page="{&quot;props&quot;:{&quot;game&quot;:{&quot;hash&quot;:&quot;elden-ring&quot;},&quot;maps&quot;:[{&quot;hash&quot;:&quot;later&quot;,&quot;title&quot;:&quot;Later&quot;,&quot;published&quot;:true,&quot;order&quot;:2,&quot;logo&quot;:&quot;/img/later.webp?v=2&quot;},{&quot;hash&quot;:&quot;hidden&quot;,&quot;title&quot;:&quot;Hidden&quot;,&quot;published&quot;:false,&quot;order&quot;:0,&quot;logo&quot;:&quot;/x.png&quot;},{&quot;hash&quot;:&quot;first&quot;,&quot;title&quot;:&quot;First&quot;,&quot;published&quot;:true,&quot;order&quot;:1,&quot;logo&quot;:&quot;https://cdn.example/first.png&quot;}]}}">
            </div>
            """;

        var maps = UsefulSources.ParseMapMaster(html);

        Assert.Equal(2, maps.Count);
        Assert.Equal("First", maps[0].Title);
        Assert.Equal("https://mapmaster.io/games/elden-ring/maps/first", maps[0].Url);
        Assert.Equal("https://cdn.example/first.png", maps[0].ImageUrl);
        Assert.Equal("https://mapmaster.io/img/later.webp?v=2", maps[1].ImageUrl);
    }

    [Fact]
    public void MapGenie_ReadsCards_AndRejectsTheChallengePage()
    {
        const string html = """
            <a class="card game-item" href="/elden-ring/maps/limgrave">
              <img class="card-img-top" src="https://cdn.example/limgrave.webp" />
              <h4 class="card-title">Limgrave</h4>
            </a>
            """;
        var maps = UsefulSources.ParseMapGenie(html);
        var map = Assert.Single(maps);
        Assert.Equal("Limgrave", map.Title);
        Assert.Equal("https://mapgenie.io/elden-ring/maps/limgrave", map.Url);
        Assert.Equal("https://cdn.example/limgrave.webp", map.ImageUrl);
        Assert.Empty(UsefulSources.ParseMapGenie("<title>Client Challenge</title>"));
    }

    [Fact]
    public void PowerPyx_KeepsOnlyTheNamedGame()
    {
        const string html = """
            <article class="entry">
              <h2 class="entry-title"><a class="entry-title-link" href="https://www.powerpyx.com/elden-ring-guide/">Elden Ring Guide</a></h2>
              <time class="entry-time">February 25, 2022</time>
            </article>
            <article class="entry">
              <h2 class="entry-title"><a class="entry-title-link" href="https://www.powerpyx.com/nightreign/">Elden Ring Nightreign</a></h2>
            </article>
            """;
        var guides = UsefulSources.ParsePowerPyx(html, "Elden Ring");
        Assert.Equal("Elden Ring Guide", Assert.Single(guides).Title);
        Assert.Equal("February 25, 2022", guides[0].Date);

        const string json = """
            [{"title":{"rendered":"Elden Ring Walkthrough"},"link":"https://www.powerpyx.com/elden-ring/","date":"2022-02-25"},
             {"title":{"rendered":"Other Game"},"link":"https://www.powerpyx.com/other/","date":"2022-01-01"}]
            """;
        Assert.Equal("https://www.powerpyx.com/elden-ring/", Assert.Single(UsefulSources.ParsePowerPyxJson(json, "Elden Ring")).Url);
    }

    [Fact]
    public void StopGame_StripsTheWalkthroughPrefix()
    {
        const string html = """
            <article data-material-card="1">
              <a href="/show/12345" aria-label="Прохождение: Elden Ring">text</a>
            </article>
            """;
        var guide = Assert.Single(UsefulSources.ParseStopGame(html));
        Assert.Equal("Elden Ring", guide.Title);
        Assert.Equal("https://stopgame.ru/show/12345", guide.Url);
    }

    [Fact]
    public void Hltb_ConvertsSecondsAndReadsTheInitToken()
    {
        const string json = """
            {"data":[{"game_name":"Other","comp_main":10,"comp_plus":20,"comp_100":30},{"game_name":"Elden Ring","comp_main":100800,"comp_plus":162000,"comp_100":216000}]}
            """;
        var times = UsefulSources.ParseHltb(json, "Elden Ring");
        Assert.NotNull(times);
        Assert.Equal(28, times.MainHours);
        Assert.Equal(45, times.ExtraHours);
        Assert.Equal(60, times.CompleteHours);
        Assert.Equal("HLTB: 28ч / 45ч", times.Compact());

        var psn = UsefulSources.ParseGuideLinks(
            """
            <a href="https://psnprofiles.com/login">Log in</a>
            <a href="https://psnprofiles.com/">Home</a>
            <a href="https://psnprofiles.com/forum/1">Forum</a>
            <a href="https://psnprofiles.com/guide/123-the-witcher"><span>The Witcher — trophy guide</span></a>
            <a href="/guide/city-17-secrets"></a>
            <a href="https://psnprofiles.com/trophies/1">Trophies</a>
            """,
            "psnprofiles",
            "psnprofiles.com");
        Assert.Equal(2, psn.Count);
        Assert.Equal("The Witcher — trophy guide", psn[0].Title);
        Assert.EndsWith("/guide/123-the-witcher", psn[0].Url);
        Assert.Equal("City 17 Secrets", psn[1].Title);

        var play = UsefulSources.ParseGuideLinks(
            """
            <a href="https://www.playground.ru/login">Вход</a>
            <a href="https://www.playground.ru/">Главная</a>
            <a href="https://www.playground.ru/elden_ring/guide/map">Карта</a>
            [Прохождение](https://www.playground.ru/game/guide/walkthrough)
            <a href="https://www.playground.ru/ads/banner">Реклама</a>
            """,
            "playground",
            "playground.ru");
        Assert.Equal(2, play.Count);
        Assert.Equal("Карта", play[0].Title);
        Assert.Equal("Прохождение", play[1].Title);
        Assert.DoesNotContain(play, card => card.Url.Contains("login", StringComparison.OrdinalIgnoreCase) || card.Url.Contains("/ads", StringComparison.OrdinalIgnoreCase));

        var init = UsefulSources.ParseHltbInit("""{"token":"abc","hpKey":"search","hpVal":"xyz"}""");
        Assert.Equal(("abc", "search", "xyz"), init);
    }
}

public class UiTextTests
{
    [Fact]
    public void Apply_TranslatesButtonsAndRestoresEnglish()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var russian = UiText.OverrideLanguage("ru");
                var button = new System.Windows.Controls.Button { Content = "Save" };
                var check = new System.Windows.Controls.CheckBox { Content = "Start with Windows" };
                var panel = new System.Windows.Controls.StackPanel();
                panel.Children.Add(button);
                panel.Children.Add(check);
                UiText.Apply(panel);
                if (!string.Equals(button.Content as string, "Сохранить", StringComparison.Ordinal))
                    throw new InvalidOperationException(button.Content as string);
                if (!string.Equals(check.Content as string, "Запускать с Windows", StringComparison.Ordinal))
                    throw new InvalidOperationException(check.Content as string);
                using (UiText.OverrideLanguage("en"))
                {
                    UiText.Apply(panel);
                    if (!string.Equals(button.Content as string, "Save", StringComparison.Ordinal))
                        throw new InvalidOperationException(button.Content as string);
                }

                using var russianAgain = UiText.OverrideLanguage("ru");
                var tip = new System.Windows.Controls.RadioButton { ToolTip = "Top left" };
                panel.Children.Add(tip);
                UiText.Apply(panel);
                if (!string.Equals(tip.ToolTip as string, "Слева сверху", StringComparison.Ordinal))
                    throw new InvalidOperationException(tip.ToolTip as string);
                using (UiText.OverrideLanguage("en"))
                {
                    UiText.Apply(panel);
                    if (!string.Equals(button.Content as string, "Save", StringComparison.Ordinal))
                        throw new InvalidOperationException(button.Content as string);
                    if (!string.Equals(tip.ToolTip as string, "Top left", StringComparison.Ordinal))
                        throw new InvalidOperationException(tip.ToolTip as string);
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            throw error;
    }

    [Fact]
    public void Apply_TranslatesPlainTextAndInlinesWithoutThrowing()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var russian = UiText.OverrideLanguage("ru");
                var plain = new System.Windows.Controls.TextBlock { Text = "Save" };
                var rich = new System.Windows.Controls.TextBlock();
                rich.Inlines.Add(new System.Windows.Documents.Run("Cancel"));
                rich.Inlines.Add(new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Close"))
                {
                    NavigateUri = new Uri("https://example.com")
                });
                var panel = new System.Windows.Controls.StackPanel();
                panel.Children.Add(plain);
                panel.Children.Add(rich);
                UiText.Apply(panel);
                if (plain.Text != "Сохранить")
                    throw new InvalidOperationException(plain.Text);
                if (!rich.Inlines.OfType<System.Windows.Documents.Hyperlink>().Any())
                    throw new InvalidOperationException("hyperlink was removed");
                if (string.Concat(rich.Inlines.Select(inline => inline is System.Windows.Documents.Run run ? run.Text : ((System.Windows.Documents.Hyperlink)inline).Inlines.OfType<System.Windows.Documents.Run>().First().Text)) != "ОтменаЗакрыть")
                    throw new InvalidOperationException("inline text");
                using (UiText.OverrideLanguage("en"))
                {
                    UiText.Apply(panel);
                    if (plain.Text != "Save")
                        throw new InvalidOperationException(plain.Text);
                    var restored = string.Concat(rich.Inlines.Select(inline => inline is System.Windows.Documents.Run run ? run.Text : ((System.Windows.Documents.Hyperlink)inline).Inlines.OfType<System.Windows.Documents.Run>().First().Text));
                    if (restored != "CancelClose")
                        throw new InvalidOperationException(restored);
                }

                using (UiText.OverrideLanguage("ru"))
                    Assert.Equal("Установить и настроить Achievement Overlay", UiText.ConnoisseurDescription());
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            throw error;
    }

    [Fact]
    public void RussianIsTheDefault_AndEnglishRoundTrips()
    {
        using (UiText.OverrideLanguage(null))
        {
            Assert.Equal("Общие", UiText.T("General"));
            Assert.Equal("Механик", UiText.GearheadTitle());
        }

        using (UiText.OverrideLanguage("en"))
        {
            Assert.Equal("General", UiText.T("Общие"));
            Assert.Equal("Gearhead", UiText.T("Механик"));
        }

        using var russian = UiText.OverrideLanguage("ru");
        Assert.Equal("Achievement Overlay — Настройки", UiText.T("Achievement Overlay — Settings"));
        Assert.Equal("Слева сверху", UiText.T("Top left"));
        Assert.Equal("Поиск в магазине Steam…", UiText.T("Searching the Steam store…"));
        Assert.Equal("Скопировано в буфер.", UiText.T("Copied to the clipboard."));
        Assert.Equal("панель геймпада", UiText.T("the gamepad panel"));
        Assert.NotEqual(
            "Fetches achievement schemas and icons while adding a game. Get one at steamcommunity.com/dev/apikey — it's only needed during that, so you can revoke it straight after.",
            UiText.T("Fetches achievement schemas and icons while adding a game. Get one at steamcommunity.com/dev/apikey — it's only needed during that, so you can revoke it straight after."));
        Assert.NotEqual(
            "The tool searches the folder you pick — including deeply nested Unreal Engine paths — for the game's Steam library file (steam_api64.dll or steam_api.dll). That file's folder is where the achievement configuration will be written.",
            UiText.T("The tool searches the folder you pick — including deeply nested Unreal Engine paths — for the game's Steam library file (steam_api64.dll or steam_api.dll). That file's folder is where the achievement configuration will be written."));
        Assert.Contains("firecrawl.dev", UiText.T("The real text can be fetched from SteamDB, which is behind Cloudflare, so the tool reads it through Firecrawl — a hosted scraper. Create a free account at firecrawl.dev, copy your API key, and paste it below."));
    }

    [Fact]
    public void LibraryShelfSummary_UsesTheShelfAndRussianPlurals()
    {
        using (UiText.OverrideLanguage("ru"))
        {
            Assert.Equal("Установлено на ПК 1 игра", UiText.LibraryShelfSummary(1, archive: false));
            Assert.Equal("Установлено на ПК 2 игры", UiText.LibraryShelfSummary(2, archive: false));
            Assert.Equal("Установлено на ПК 7 игр", UiText.LibraryShelfSummary(7, archive: false));
            Assert.Equal("Установлено на ПК 21 игра", UiText.LibraryShelfSummary(21, archive: false));
            Assert.Equal("В архиве 12 игр", UiText.LibraryShelfSummary(12, archive: true));
            Assert.Equal("В архиве 22 игры", UiText.LibraryShelfSummary(22, archive: true));
        }

        using (UiText.OverrideLanguage("en"))
        {
            Assert.Equal("Installed on PC: 1 game", UiText.LibraryShelfSummary(1, archive: false));
            Assert.Equal("Installed on PC: 7 games", UiText.LibraryShelfSummary(7, archive: false));
            Assert.Equal("In archive: 12 games", UiText.LibraryShelfSummary(12, archive: true));
        }
    }

    [Fact]
    public void OverrideLanguage_DoesNotChangeAnotherThread()
    {
        using var english = UiText.OverrideLanguage("en");
        Assert.Equal("recent achievements", UiText.T("recent achievements"));

        // AsyncLocal follows ExecutionContext, and Thread.Start copies that context.
        // Suppress the copy so this thread reads the process default, the same way a
        // parallel test that never called OverrideLanguage does.
        string? other = null;
        using (ExecutionContext.SuppressFlow())
        {
            var thread = new Thread(() => other = UiText.T("recent achievements"));
            thread.Start();
            thread.Join();
        }

        Assert.Equal("недавние достижения", other);
        Assert.Equal("recent achievements", UiText.T("recent achievements"));
    }
}
