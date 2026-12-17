using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class StrategeSlugTests
{
    [Fact]
    public void FromDisplayName_MatchesEveryPhantomBladeZeroTrophy()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "phantom-blade-zero-slugs.json");
        var table = JsonSerializer.Deserialize<SlugTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        Assert.Equal(36, table.Rows.Count);
        Assert.Equal("phantom_blade_zero", StrategeSlug.FromDisplayName(table.Game));
        foreach (var row in table.Rows)
            Assert.Equal(row.Slug, StrategeSlug.FromDisplayName(row.English));
    }

    [Fact]
    public void FromDisplayName_KeepsASubtitleAndDropsTheColon()
        => Assert.Equal("the_witcher_3_wild_hunt", StrategeSlug.FromDisplayName("The Witcher 3: Wild Hunt"));

    [Fact]
    public void FromDisplayName_StripsAccents()
        => Assert.Equal("god_of_war_ragnarok", StrategeSlug.FromDisplayName("God of War Ragnarök"));

    private sealed class SlugTable
    {
        public string Game { get; set; } = "";
        public List<SlugRow> Rows { get; set; } = new();
    }

    private sealed class SlugRow
    {
        public string English { get; set; } = "";
        public string Slug { get; set; } = "";
    }
}

public class StrategePageTests
{
    [Fact]
    public void ParseTips_PromisingSigns_ReadsAuthorDateHeartsAndText()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-promising-signs.html"));
        var tips = StrategePages.ParseTips(html);

        var tip = Assert.Single(tips);
        Assert.Equal("AshJsp", tip.Author);
        Assert.Equal("30.06.2025 в 04:51", tip.Date);
        Assert.Equal(3, tip.Hearts);
        Assert.Equal("Нужно нажать на крестовине \"Вниз\" и выбрать запрос о помощи в одном из разделов", tip.Text);
        Assert.Equal("https://stratege.ru/forums/customavatars/avatar138024_2.gif", tip.AvatarUrl);
        Assert.DoesNotContain("<", tip.Author);
        Assert.DoesNotContain("<", tip.Text);

        var reply = Assert.Single(tip.Replies);
        Assert.Equal("danilsolovev", reply.Author);
        Assert.Equal(2, reply.Level);
        Assert.Equal("Также можно поставить улучшение АСАД на автоматическую поставку знаков помощи", reply.Text);
        Assert.Contains(reply.Parts, part => part.Kind == "image" && part.Url == "https://stratege.ru/sites/all/tips/help-sign.jpg");
        Assert.Contains(reply.Parts, part => part.Kind == "spoiler" && part.Text == "секретный порядок кнопок");
        Assert.Equal("https://stratege.ru/sites/all/images/avatar/default/DefaultAvatar80.png", reply.AvatarUrl);
    }

    [Fact]
    public void ParseTips_RealDefyPage_DoesNotTreatTheAvatarAsTheAuthor()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-defy-destiny.html"));
        var tips = StrategePages.ParseTips(html);

        Assert.Equal("Renik", tips[0].Author);
        Assert.Equal("01.11.2026 в 15:24", tips[0].Date);
        Assert.Equal(4, tips[0].Hearts);
        Assert.StartsWith("Обязательно проверяйте сообщения от Инанис", tips[0].Text);
        Assert.Contains("avatar35445_2.gif", tips[0].AvatarUrl);
        Assert.DoesNotContain("<", tips[0].Author);
        Assert.DoesNotContain("<img", tips[0].Text);

        Assert.Contains(tips[0].Replies, reply => reply.Author == "alex-bar90" && reply.Hearts == 1);
    }

    [Fact]
    public void ParseTips_RealScarletPage_KeepsTheLinkAndTheLineBreak()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-scarlet-wraithblade.html"));
        var tips = StrategePages.ParseTips(html);

        var tip = Assert.Single(tips);
        Assert.Equal("Sheamus74rus", tip.Author);
        Assert.Contains("Лилию плоти", tip.Text);
        Assert.Contains("\n", tip.Text);
        Assert.Contains(tip.Parts, part => part.Kind == "link" && part.Text.Contains("The Healer"));
        var reply = Assert.Single(tip.Replies);
        Assert.Equal("alex-bar90", reply.Author);
        Assert.Contains("запорол себе платину", reply.Text);
    }

    [Fact]
    public void ParseTips_DawnwalkerHero_KeepsTheFullSizeGalleryImage()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-dawnwalker-hero.html"));
        var tips = StrategePages.ParseTips(html);

        var tip = Assert.Single(tips);
        Assert.Equal("kneesocks", tip.Author);
        Assert.Equal("11.09.2026 в 14:55", tip.Date);
        Assert.Contains("северо-запад карты", tip.Text);
        var image = Assert.Single(tip.Parts, part => part.Kind == "image");
        Assert.Equal("https://www.stratege.ru/forums/files/gallery/1/72e/cf6/60e3256ff188e17c4a3f292a3614e156.jpg", image.Url);
        Assert.DoesNotContain(tip.Parts, part => part.Kind == "link");
        Assert.Equal("Crazybasil", Assert.Single(tip.Replies).Author);
    }

    [Fact]
    public void ParseTips_LazyImage_PrefersDataSrcOverThePlaceholder()
    {
        const string html = """
            <div class="tshlsunqel_all_box tshlsunqel_level_box_num_1">
              <div class="tshlsunqel_text">Карта
                <img src="/sites/all/images/blank.gif" data-src="//static.stratege.ru/tips/map.png" />
                <div style="background-image:url(/sites/all/tips/extra.jpg)"></div>
              </div>
            </div>
            """;

        var tip = Assert.Single(StrategePages.ParseTips(html));
        Assert.Contains(tip.Parts, part => part.Kind == "image" && part.Url == "https://static.stratege.ru/tips/map.png");
        Assert.Contains(tip.Parts, part => part.Kind == "image" && part.Url == "https://stratege.ru/sites/all/tips/extra.jpg");
    }

    [Fact]
    public void Load_DiscardsACacheFromThePreviousSchema()
    {
        var root = Path.Combine(Path.GetTempPath(), "tip-schema-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var cache = new StrategeTipCache(root);
            File.WriteAllText(cache.PathFor("4115450"), """
                {"Schema":0,"AppId":"4115450","Achievements":{"A":{"Status":"ok","FetchedUnix":1,"Tips":[{"Author":"<img>","Text":""}]}}}
                """);

            var loaded = cache.Load("4115450");

            Assert.Empty(loaded.Achievements);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Load_KeepsSchema2Tips_AndAsksToRefreshForPictures()
    {
        var root = Path.Combine(Path.GetTempPath(), "tip-schema-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var cache = new StrategeTipCache(root);
            File.WriteAllText(cache.PathFor("3751260"), """
                {"Schema":2,"AppId":"3751260","Achievements":{"Hero":{"Status":"ok","FetchedUnix":1700000000,"Tips":[{"Author":"kneesocks","Text":"Идете сюда","Parts":[{"Kind":"text","Text":"Идете сюда"}]}]}}}
                """);

            var loaded = cache.Load("3751260");

            Assert.True(loaded.NeedsImageRefresh);
            Assert.Equal("kneesocks", loaded.Achievements["Hero"].Tips[0].Author);
            Assert.Equal("Идете сюда", loaded.Achievements["Hero"].Tips[0].Text);

            var header = TipHeaderState.Describe(true, loaded, DateTimeOffset.Parse("2026-12-17T12:00:00Z"), false, 0, 0);
            Assert.Equal("Обновить подсказки", header.ButtonText);
            Assert.Contains("есть новые картинки — обновите", header.Label);
            Assert.True(header.Highlighted);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ParseTrophyList_ReadsTheEnglishNameAndTheSlug()
    {
        const string html = """
            <a href="/ps5/trophies/phantom_blade_zero/spisok/will_we_meet_again_vopros">Will We Meet Again? / Увидимся ли вновь?</a>
            """;

        var list = StrategePages.ParseTrophyList(html, "ps5", "phantom_blade_zero");

        var trophy = Assert.Single(list);
        Assert.Equal("Will We Meet Again?", trophy.EnglishName);
        Assert.Equal("will_we_meet_again_vopros", trophy.Slug);
        Assert.Equal("https://stratege.ru/ps5/trophies/phantom_blade_zero/spisok/will_we_meet_again_vopros", trophy.Url);
    }

    [Fact]
    public void ParseTrophyList_ReadsTheSplitFictionMapWhenSpisokLinksAreAbsent()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-split-fiction-trophies.html"));

        var list = StrategePages.ParseTrophyList(html, "ps5", "split_fiction");

        Assert.Equal(21, list.Count);
        var bookworms = Assert.Single(list, trophy => trophy.Slug == "bookworms");
        Assert.Equal("https://stratege.ru/ps5/trophies/split_fiction/ves_mir/bookworms", bookworms.Url);
        Assert.Contains(list, trophy => trophy.Slug == "are_we_the_baddies_vopros");

        var index = StrategePages.Index(list);
        Assert.True(StrategePages.TryFind(index, "Bookworms", out var found));
        Assert.Equal(bookworms.Url, found!.Url);
        Assert.True(StrategePages.TryFind(index, "Are We the Baddies?", out var question));
        Assert.Equal("are_we_the_baddies_vopros", question!.Slug);

        var pages = StrategePages.ListPages(html, "ps5", "split_fiction");
        Assert.Contains("https://stratege.ru/ps5/games/split_fiction/trophies/kitai", pages);
    }

    [Fact]
    public void ParseTrophyList_ReadsBlackMythWukongAndAw10Path()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-wukong-trophies.html"));

        var list = StrategePages.ParseTrophyList(html, "ps5", "black_myth_wukong");

        Assert.Equal(36, list.Count);
        var fulfillment = Assert.Single(list, trophy => trophy.Slug == "final_fulfillment");
        Assert.Equal("https://stratege.ru/ps5/trophies/black_myth_wukong/spisok/final_fulfillment", fulfillment.Url);

        const string windows = """
            var gjs_tlinks = {1: "/w10/trophies/black_myth_wukong/spisok/home_is_behind"};
            """;
        var onWindows = StrategePages.ParseTrophyList(windows, "w10", "black_myth_wukong");
        var home = Assert.Single(onWindows);
        Assert.Equal("https://stratege.ru/w10/trophies/black_myth_wukong/spisok/home_is_behind", home.Url);
    }

    [Fact]
    public void Expand_FillsPlatformGameAndTrophy()
    {
        var list = StrategeSources.Expand(StrategeSources.DefaultTemplates[0], "w10", "black_myth_wukong");
        Assert.Equal("https://stratege.ru/w10/games/black_myth_wukong/trophies/spisok?nax=1&sort=1", list);

        var page = StrategeSources.Expand(StrategeSources.DefaultTemplates[1], "ps5", "black_myth_wukong");
        Assert.Equal("https://stratege.ru/ps5/games/black_myth_wukong/trophies", page);

        var tip = StrategeSources.Expand(StrategeSources.DefaultTemplates[2], "ps5", "black_myth_wukong", "final_fulfillment");
        Assert.Equal("https://stratege.ru/ps5/trophies/black_myth_wukong/spisok/final_fulfillment?nax=1&sort_helps=3", tip);
        Assert.Equal(tip, StrategeSources.TipRequest(tip));

        Assert.True(StrategeSources.TryReadGameUrl(
            "https://stratege.ru/w10/games/black_myth_wukong/trophies",
            out var platform,
            out var game));
        Assert.Equal("w10", platform);
        Assert.Equal("black_myth_wukong", game);
    }

    [Fact]
    public void IsGamePage_RejectsTheGenericCatalog()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-generic-page.html"));

        Assert.False(StrategePages.IsGamePage(html, "Phantom Blade Zero"));
    }

    [Fact]
    public void Header_ShowsCollectUntilThereIsACache_AndMarksAMonthOldCache()
    {
        var now = DateTimeOffset.Parse("2026-12-16T12:00:00Z");
        var empty = TipHeaderState.Describe(true, new StrategeGameTips(), now, false, 0, 0);
        Assert.Equal("Собрать подсказки", empty.ButtonText);
        Assert.Equal("Подсказки ещё не собраны", empty.Label);
        Assert.True(empty.Highlighted);
        Assert.True(empty.Enabled);

        var stamp = now.AddDays(-2);
        var fresh = TipHeaderState.Describe(true, CacheAt(stamp), now, false, 0, 0);
        Assert.Equal("Обновить подсказки", fresh.ButtonText);
        Assert.Equal($"Собраны: {stamp.ToLocalTime():dd.MM.yyyy HH:mm}", fresh.Label);
        Assert.False(fresh.Highlighted);

        var month = TipHeaderState.Describe(true, CacheAt(now.AddDays(-30)), now, false, 0, 0);
        Assert.False(month.Highlighted);
        var older = TipHeaderState.Describe(true, CacheAt(now.AddDays(-30).AddSeconds(-1)), now, false, 0, 0);
        Assert.True(older.Highlighted);
        Assert.Contains("устарели", older.Label);

        var running = TipHeaderState.Describe(true, CacheAt(now.AddDays(-2)), now, true, 12, 36);
        Assert.Equal("Сбор… 12/36", running.ButtonText);
        Assert.False(running.Enabled);
        Assert.Null(running.Label);

        var off = TipHeaderState.Describe(false, CacheAt(now.AddDays(-2)), now, false, 0, 0);
        Assert.False(off.Visible);
    }

    private static StrategeGameTips CacheAt(DateTimeOffset fetched) => new()
    {
        AppId = "1",
        Achievements = new Dictionary<string, StrategeAchievementTips>
        {
            ["A"] = new() { Status = "ok", FetchedUnix = fetched.ToUnixTimeSeconds(), Tips = new List<StrategeTip> { new() { Text = "x" } } }
        }
    };
}

public class FreshUnlockTests
{
    [Fact]
    public void ShouldNotifyFreshUnlock_TreatsARecentTimeAsNewAndAnOldTimeAsImported()
    {
        var start = 1_700_000_000L;
        Assert.True(AchievementWatcher.ShouldNotifyFreshUnlock(start, start, start));
        Assert.True(AchievementWatcher.ShouldNotifyFreshUnlock(start - 120, start, start));
        Assert.False(AchievementWatcher.ShouldNotifyFreshUnlock(start - 121, start, start));
        Assert.True(AchievementWatcher.ShouldNotifyFreshUnlock(0, start, start));
        Assert.False(AchievementWatcher.ShouldNotifyFreshUnlock(0, start, start - 5));
        Assert.True(AchievementWatcher.ShouldNotifyFirstProgress(start, start));
        Assert.False(AchievementWatcher.ShouldNotifyFirstProgress(start - 1, start));
    }
}

public class StrategeCollectionTests
{
    [Fact]
    public void SaveAchievement_MergesIntoTheFileInsteadOfReplacingIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "tip-merge-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cache = new StrategeTipCache(root);
            cache.SaveAchievement("1", "A", Tip("a"), "game", "ps5");
            var stale = cache.Load("1");
            cache.SaveAchievement("1", "B", Tip("b"), "game", "ps5");
            stale.Achievements["C"] = Tip("c");
            cache.SaveAchievement("1", "C", Tip("c"), "game", "ps5");

            var loaded = cache.Load("1");
            Assert.Equal(new[] { "A", "B", "C" }, loaded.Achievements.Keys.OrderBy(key => key).ToArray());
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Subscribe_DoesNotFetch_UntilCollectIsClicked()
    {
        await using var fixture = await CollectionFixture.Start();
        var calls = 0;
        fixture.Service.Subscribe("1", _ => calls++);
        _ = fixture.Service.Cache.Load("1");
        await Task.Delay(200);

        Assert.Equal(0, calls);
        Assert.Equal(0, fixture.Handler.Count);

        fixture.Service.BeginCollect("1", "Test Game", One("Alpha"));
        await fixture.Handler.WaitUntil(count => count >= 1);
        Assert.True(fixture.Service.IsCollecting("1"));
        await fixture.Finish("1");
    }

    [Fact]
    public async Task ASecondCollectForTheSameGame_DoesNotRunAgain_AndUnsubscribingDoesNotStopIt()
    {
        await using var fixture = await CollectionFixture.Start();
        var kept = 0;
        var dropped = 0;
        fixture.Service.Subscribe("1", _ => kept++);
        var subscription = fixture.Service.Subscribe("1", _ => dropped++);
        fixture.Service.BeginCollect("1", "Test Game", One("Alpha"));
        var started = dropped;
        subscription.Dispose();
        fixture.Service.BeginCollect("1", "Test Game", One("Alpha"));

        await fixture.Finish("1");
        await Task.Delay(200);

        Assert.Equal(started, dropped);
        Assert.True(kept > started);
        Assert.False(fixture.Service.IsCollecting("1"));
        Assert.Equal(3, fixture.Handler.Count);
        Assert.True(fixture.Service.Cache.Load("1").Achievements.ContainsKey("Alpha"));

        fixture.Service.BeginCollect("1", "Test Game", One("Alpha"));
        await fixture.Finish("1");
        Assert.Equal(6, fixture.Handler.Count);
    }

    [Fact]
    public async Task AnOverrideUrl_IsRequestedBeforeTheTemplates()
    {
        var root = Path.Combine(Path.GetTempPath(), "tip-override-" + Guid.NewGuid().ToString("N"));
        var handler = new ScriptedHandler();
        var sources = new StrategeSources
        {
            Platforms = ["ps5"],
            Templates = StrategeSources.DefaultTemplates.ToList(),
            GameUrls = new Dictionary<string, string>
            {
                ["2358720"] = "https://stratege.ru/w10/games/black_myth_wukong/trophies"
            }
        };
        var service = new StrategeTipService(new StrategeTipCache(root), handler, TimeSpan.Zero, () => true, () => sources);
        try
        {
            service.BeginCollect("2358720", "Black Myth: Wukong", One("Home is Behind"));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var pending = await handler.Take(timeout.Token);
            Assert.Equal("https://stratege.ru/w10/games/black_myth_wukong/trophies", pending.Url.AbsoluteUri);
            pending.Body.SetResult("<title>Трофеи Black Myth: Wukong</title>");
        }
        finally
        {
            service.Dispose();
            await handler.DisposeAsync();
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Collect_StoresTheFullSizeGalleryImageUnderTheAppId()
    {
        var root = Path.Combine(Path.GetTempPath(), "tip-image-" + Guid.NewGuid().ToString("N"));
        var handler = new ScriptedHandler();
        var service = new StrategeTipService(new StrategeTipCache(root), handler, TimeSpan.Zero, () => true);
        var fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-dawnwalker-hero.html"));
        try
        {
            service.BeginCollect("3751260", "The Blood of Dawnwalker", new[] { ("Hero", "A Hero They Deserve") });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var sawImage = false;
            while (!sawImage)
            {
                var pending = await handler.Take(timeout.Token);
                var url = pending.Url.AbsoluteUri;
                if (url.Contains("/forums/files/gallery/1/", StringComparison.Ordinal))
                {
                    pending.Body.SetResult("jpeg");
                    sawImage = true;
                }
                else if (url.Contains("/games/", StringComparison.Ordinal))
                {
                    pending.Body.SetResult("""
                        <title>Трофеи The Blood of Dawnwalker</title>
                        <a href="/ps5/trophies/the_blood_of_dawnwalker/spisok/a_hero_they_deserve">A Hero They Deserve / Герой</a>
                        """);
                }
                else
                {
                    pending.Body.SetResult(fixture);
                }
            }

            while (service.IsCollecting("3751260"))
            {
                if (handler.TryRead(out var extra) && extra != null)
                    extra.Body.SetResult(fixture);
                else
                    await Task.Delay(15, timeout.Token);
            }

            var saved = service.Cache.Load("3751260");
            Assert.Equal(StrategeGameTips.CurrentSchema, saved.Schema);
            Assert.False(saved.NeedsImageRefresh);
            var image = Assert.Single(saved.Achievements["Hero"].Tips[0].Parts, part => part.Kind == "image");
            Assert.Contains("/gallery/1/", image.Url);
            Assert.False(string.IsNullOrEmpty(image.LocalPath));
            Assert.True(File.Exists(image.LocalPath));
            Assert.Contains(Path.Combine("images", "3751260"), image.LocalPath!);
            Assert.DoesNotContain("/gallery/2/", image.Url);
        }
        finally
        {
            service.Dispose();
            await handler.DisposeAsync();
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Collect_RefetchesAStoredMiss()
    {
        await using var fixture = await CollectionFixture.Start();
        fixture.Service.Cache.SaveAchievement(
            "1",
            "Alpha",
            new StrategeAchievementTips { Status = "not-found", FetchedUnix = 10 },
            "test_game",
            "ps5");

        fixture.Service.BeginCollect("1", "Test Game", One("Alpha"));
        await fixture.Handler.WaitUntil(count => count >= 1);
        await fixture.Finish("1");

        Assert.Equal(3, fixture.Handler.Count);
        Assert.Equal("ok", fixture.Service.Cache.Load("1").Achievements["Alpha"].Status);
    }

    [Fact]
    public async Task ALaterSave_IsKeptWhenTheCollectionMergesTheNextAchievement()
    {
        await using var fixture = await CollectionFixture.Start();
        fixture.Service.BeginCollect("1", "Test Game", new[] { ("One", "One"), ("Two", "Two") });
        await fixture.Respond(3);
        await fixture.Handler.WaitUntil(count => count >= 4);
        Assert.True(fixture.Service.Cache.Load("1").Achievements.ContainsKey("One"));

        fixture.Service.Cache.SaveAchievement("1", "Extra", Tip("extra"), "test_game", "ps5");
        await fixture.Finish("1");

        var keys = fixture.Service.Cache.Load("1").Achievements.Keys.OrderBy(key => key).ToArray();
        Assert.Equal(new[] { "Extra", "One", "Two" }, keys);
    }

    [Fact]
    public async Task ASecondGame_WaitsForTheGate_ThenRuns()
    {
        await using var fixture = await CollectionFixture.Start();
        fixture.Service.BeginCollect("1", "Test Game", One("Alpha"));
        await fixture.Handler.WaitUntil(count => count >= 1);
        fixture.Service.BeginCollect("2", "Other Game", One("Beta"));
        await Task.Delay(200);

        Assert.Equal(1, fixture.Handler.Count);
        Assert.True(fixture.Service.IsCollecting("1"));
        Assert.True(fixture.Service.IsCollecting("2"));

        await fixture.Finish("1");
        await fixture.Finish("2");

        Assert.Equal(6, fixture.Handler.Count);
        Assert.True(fixture.Service.Cache.Load("2").Achievements.ContainsKey("Beta"));
    }

    private static List<(string ApiName, string EnglishName)> One(string name) => new() { (name, name) };

    private static StrategeAchievementTips Tip(string text) => new()
    {
        Status = "ok",
        FetchedUnix = 1_700_000_000,
        Tips = new List<StrategeTip> { new() { Text = text } }
    };

    private sealed class CollectionFixture : IAsyncDisposable
    {
        public ScriptedHandler Handler { get; }
        public StrategeTipService Service { get; }
        private readonly string _root;

        private CollectionFixture(ScriptedHandler handler, StrategeTipService service, string root)
        {
            Handler = handler;
            Service = service;
            _root = root;
        }

        public static Task<CollectionFixture> Start()
        {
            var root = Path.Combine(Path.GetTempPath(), "tip-run-" + Guid.NewGuid().ToString("N"));
            var handler = new ScriptedHandler();
            var service = new StrategeTipService(new StrategeTipCache(root), handler, TimeSpan.Zero, () => true);
            return Task.FromResult(new CollectionFixture(handler, service, root));
        }

        public async Task Respond(int count)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            for (var i = 0; i < count; i++)
            {
                var pending = await Handler.Take(timeout.Token);
                pending.Body.SetResult(Page(pending.Url));
            }
        }

        public async Task Finish(string appId)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (Service.IsCollecting(appId))
            {
                if (Handler.TryRead(out var pending))
                    pending!.Body.SetResult(Page(pending.Url));
                else
                    await Task.Delay(15, timeout.Token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            Service.Dispose();
            await Handler.DisposeAsync();
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        private static string Page(Uri url)
        {
            if (url.AbsolutePath.Contains("/games/", StringComparison.Ordinal))
                return "<title>Трофеи Test Game</title>";
            return "<title>Трофей Sample</title>";
        }
    }

    private sealed class ScriptedHandler : HttpMessageHandler, IAsyncDisposable
    {
        private readonly Channel<Pending> _pending = Channel.CreateUnbounded<Pending>();
        private int _count;

        public int Count => _count;

        public bool TryRead(out Pending? pending) => _pending.Reader.TryRead(out pending);

        public async Task WaitUntil(Func<int, bool> ready)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!ready(Count))
                await Task.Delay(15, timeout.Token);
        }

        public async Task<Pending> Take(CancellationToken cancellationToken)
        {
            return await _pending.Reader.ReadAsync(cancellationToken);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _count);
            var body = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            await _pending.Writer.WriteAsync(new Pending(request.RequestUri!, body), cancellationToken).ConfigureAwait(false);
            var html = await body.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(html, Encoding.UTF8, "text/html")
            };
        }

        public ValueTask DisposeAsync()
        {
            _pending.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }

    private sealed record Pending(Uri Url, TaskCompletionSource<string> Body);
}
