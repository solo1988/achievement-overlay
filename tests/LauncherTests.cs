using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class LauncherTests
{
    [Fact]
    public void LaunchHistory_RecordsAndReadsTheNewestStamp()
    {
        var path = Path.Combine(Path.GetTempPath(), "launch-" + Guid.NewGuid().ToString("N"), "launch-history.json");
        try
        {
            var history = new LaunchHistory(path);
            history.RecordLaunch("10", DateTime.UnixEpoch.AddSeconds(50));
            history.RecordLaunch("10", DateTime.UnixEpoch.AddSeconds(40));
            Assert.Equal(50, history.GetLastLaunch("10"));
            Assert.Equal(50, new LaunchHistory(path).GetLastLaunch("10"));
            Assert.Equal(0, history.GetLastLaunch("99"));
        }
        finally
        {
            var dir = Path.GetDirectoryName(path);
            if (dir != null && Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void LastPlayedUtc_TakesTheNewestOfLaunchSaveAndUnlock()
    {
        var root = Path.Combine(Path.GetTempPath(), "played-" + Guid.NewGuid().ToString("N"));
        var saves = Path.Combine(root, "saves");
        Directory.CreateDirectory(Path.Combine(saves, "7"));
        try
        {
            var playtime = Path.Combine(saves, "7", "playtime.txt");
            File.WriteAllText(playtime, "12");
            File.SetLastWriteTimeUtc(playtime, DateTime.UnixEpoch.AddSeconds(80));
            var history = new LaunchHistory(Path.Combine(root, "launch-history.json"));
            history.RecordLaunch("7", DateTime.UnixEpoch.AddSeconds(20));
            Assert.Equal(80, LaunchHistory.LastPlayedUtc("7", [saves], history, 30));
            Assert.Equal(90, LaunchHistory.LastPlayedUtc("7", [saves], history, 90));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void GameExecutableFinder_PrefersTheGameBinaryAndSkipsHelpers()
    {
        var root = Path.Combine(Path.GetTempPath(), "exe-" + Guid.NewGuid().ToString("N"), "Hades");
        Directory.CreateDirectory(Path.Combine(root, "Binaries", "Win64"));
        Directory.CreateDirectory(Path.Combine(root, "_CommonRedist"));
        try
        {
            File.WriteAllBytes(Path.Combine(root, "unins000.exe"), new byte[100]);
            File.WriteAllBytes(Path.Combine(root, "UnityCrashHandler64.exe"), new byte[200]);
            File.WriteAllBytes(Path.Combine(root, "_CommonRedist", "vcredist_x64.exe"), new byte[300]);
            File.WriteAllBytes(Path.Combine(root, "Hades.exe"), new byte[4000]);
            File.WriteAllBytes(Path.Combine(root, "Binaries", "Win64", "Hades-Win64-Shipping.exe"), new byte[8000]);

            Assert.True(GameExecutableFinder.IsRejected("unins000"));
            Assert.True(GameExecutableFinder.IsRejected("UnityCrashHandler64"));
            Assert.True(GameExecutableFinder.Score(Path.Combine(root, "Hades.exe"), root, "Hades")
                > GameExecutableFinder.Score(Path.Combine(root, "unins000.exe"), root, "Hades"));

            var found = GameExecutableFinder.Find(root, "Hades");
            Assert.NotNull(found);
            Assert.Contains("Hades", Path.GetFileName(found), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("unins", found, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Crash", found, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(root)!, true);
        }
    }

    [Fact]
    public void GameExecutableFinder_IgnoresGeneratorFolders()
    {
        Assert.True(GameExecutableFinder.IsGeneratorPath(@"C:\Tools\GENERATE_ACHIEVS\Hades\steam_settings\achievements.json"));
        Assert.True(GameExecutableFinder.IsGeneratorPath(@"D:\generate_emu_config\_OUTPUT\Hades"));
        Assert.False(GameExecutableFinder.IsGeneratorPath(@"C:\Games\Hades"));
        Assert.True(GameExecutableFinder.IsRejected("generate_emu_config"));
        Assert.True(GameExecutableFinder.IsRejected("generate_achievs"));

        var scratch = Path.Combine(Path.GetTempPath(), "gen-" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(scratch, "GENERATE_ACHIEVS", "Hades");
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllBytes(Path.Combine(root, "Hades.exe"), new byte[4000]);
            Assert.Null(GameExecutableFinder.Find(root, "Hades"));
        }
        finally
        {
            Directory.Delete(scratch, true);
        }
    }

    [Fact]
    public void OverlayLauncher_IgnoresGeneratorMetadataUnlessTheUserPickedAnExe()
    {
        var scratch = Path.Combine(Path.GetTempPath(), "launch-exe-" + Guid.NewGuid().ToString("N"));
        var generator = Path.Combine(scratch, "generate_emu_config", "_OUTPUT", "Hades");
        var real = Path.Combine(scratch, "Games", "Hades");
        Directory.CreateDirectory(Path.Combine(generator, "steam_settings"));
        Directory.CreateDirectory(real);
        File.WriteAllBytes(Path.Combine(real, "Hades.exe"), new byte[4000]);
        var settings = Path.Combine(scratch, "config.json");
        File.WriteAllText(settings, """{"gseSavesPaths":"%appdata%\\GSE Saves","gamesPaths":"C:\\Games","displayDuration":7,"recentAchievementsCount":5}""");
        try
        {
            var config = new AppConfig(settings);
            var history = new LaunchHistory(Path.Combine(scratch, "launch-history.json"));
            var generatorOnly = new OverlayLauncher(config, history, () =>
            [
                new GameInfo
                {
                    AppId = "1145360",
                    GameName = "Hades",
                    MetadataPath = Path.Combine(generator, "steam_settings", "achievements.json"),
                    SettingsDirs = [Path.Combine(generator, "steam_settings")]
                }
            ]);
            Assert.Null(generatorOnly.ResolveExe("1145360", "Hades"));

            var manual = Path.Combine(real, "Hades.exe");
            generatorOnly.SetManualExe("1145360", manual);
            Assert.Equal(manual, generatorOnly.ResolveExe("1145360", "Hades"));
        }
        finally
        {
            Directory.Delete(scratch, true);
        }
    }

    [Fact]
    public void SteamHtml_TurnsStoreMarkupIntoParagraphs()
    {
        var text = SteamHtml.ToPlainText("<p>Hello&nbsp;world</p><ul><li>One</li><li>Two</li></ul>");
        Assert.Contains("Hello", text);
        Assert.Contains("• One", text);
        Assert.Contains("• Two", text);
        Assert.DoesNotContain("<", text);
    }

    [Fact]
    public void SteamCdn_RewritesAkamaiHostsToFastly()
    {
        Assert.Equal(
            "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/1/header.jpg",
            SteamCdn.PreferFastly("https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/1/header.jpg"));
        Assert.Equal(
            "https://shared.fastly.steamstatic.com/steam/apps/1/ss_full.jpg",
            SteamCdn.PreferFastly("https://cdn.akamai.steamstatic.com/steam/apps/1/ss_full.jpg"));
        Assert.Equal(
            "https://video.fastly.steamstatic.com/store_trailers/1/movie.m3u8",
            SteamCdn.PreferFastly("https://video.akamai.steamstatic.com/store_trailers/1/movie.m3u8"));
        Assert.DoesNotContain(SteamCdn.Candidates("https://cdn.akamai.steamstatic.com/steam/apps/1/header.jpg"),
            url => url.Contains("cdn.akamai", StringComparison.Ordinal));
    }

    [Fact]
    public void GameExecutableFinder_AcceptsBatAndCmdAlongsideExe()
    {
        Assert.True(GameExecutableFinder.IsLaunchablePath(@"C:\Games\Hades\Hades.exe"));
        Assert.True(GameExecutableFinder.IsLaunchablePath(@"C:\Games\Hades\Play.BAT"));
        Assert.True(GameExecutableFinder.IsLaunchablePath(@"C:\Games\Hades\start.cmd"));
        Assert.False(GameExecutableFinder.IsLaunchablePath(@"C:\Games\Hades\readme.txt"));
        Assert.False(GameExecutableFinder.IsLaunchablePath(""));

        var root = Path.Combine(Path.GetTempPath(), "bat-" + Guid.NewGuid().ToString("N"), "Hades");
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "Play.bat"), "echo hades");
            var found = GameExecutableFinder.Find(root, "Hades");
            Assert.NotNull(found);
            Assert.Equal("Play.bat", Path.GetFileName(found), StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(root)!, true);
        }
    }

    [Fact]
    public void OverlayLauncher_ResolvesSavedBatAndBuildsExplorerStyleStartInfo()
    {
        var scratch = Path.Combine(Path.GetTempPath(), "launch-bat-" + Guid.NewGuid().ToString("N"));
        var gameDir = Path.Combine(scratch, "Hades");
        Directory.CreateDirectory(gameDir);
        var bat = Path.Combine(gameDir, "Play.bat");
        var cmd = Path.Combine(gameDir, "Play.cmd");
        File.WriteAllText(bat, "echo hades");
        File.WriteAllText(cmd, "echo hades");
        var settings = Path.Combine(scratch, "config.json");
        File.WriteAllText(settings, """{"gseSavesPaths":"%appdata%\\GSE Saves","gamesPaths":"C:\\Games","displayDuration":7,"recentAchievementsCount":5}""");
        try
        {
            var config = new AppConfig(settings);
            var history = new LaunchHistory(Path.Combine(scratch, "launch-history.json"));
            var launcher = new OverlayLauncher(config, history, () => []);
            launcher.SetManualExe("1145360", bat);
            Assert.Equal(bat, launcher.ResolveExe("1145360", "Hades"));
            Assert.True(launcher.HasExe("1145360", "Hades"));
            Assert.True(launcher.HasManualExe("1145360"));

            launcher.SetManualExe("1145360", cmd);
            Assert.Equal(cmd, launcher.ResolveExe("1145360", "Hades"));

            File.WriteAllText(Path.Combine(gameDir, "notes.txt"), "no");
            launcher.SetManualExe("1145360", Path.Combine(gameDir, "notes.txt"));
            Assert.Equal(cmd, launcher.ResolveExe("1145360", "Hades"));

            var start = OverlayLauncher.LaunchStartInfo(bat);
            Assert.Equal(bat, start.FileName);
            Assert.True(start.UseShellExecute);
            Assert.Equal(gameDir, start.WorkingDirectory);
        }
        finally
        {
            Directory.Delete(scratch, true);
        }
    }

    [Fact]
    public async Task SteamStoreDetailsCache_RewritesMediaUrlsCachesAndPrefetchesNeighbors()
    {
        var root = Path.Combine(Path.GetTempPath(), "media-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var handler = new MediaHandler();
            using var http = new HttpClient(handler);
            var cache = new SteamStoreDetailsCache(root, http);
            var parsed = SteamStoreDetailsCache.Parse("""
                {"42":{"success":true,"data":{
                  "screenshots":[
                    {"path_thumbnail":"https://cdn.akamai.steamstatic.com/steam/apps/42/ss_1_thumb.jpg","path_full":"https://cdn.akamai.steamstatic.com/steam/apps/42/ss_1.jpg"},
                    {"path_thumbnail":"https://cdn.akamai.steamstatic.com/steam/apps/42/ss_2_thumb.jpg","path_full":"https://cdn.akamai.steamstatic.com/steam/apps/42/ss_2.jpg"},
                    {"path_thumbnail":"https://cdn.akamai.steamstatic.com/steam/apps/42/ss_3_thumb.jpg","path_full":"https://cdn.akamai.steamstatic.com/steam/apps/42/ss_3.jpg"},
                    {"path_thumbnail":"https://cdn.akamai.steamstatic.com/steam/apps/42/ss_4_thumb.jpg","path_full":"https://cdn.akamai.steamstatic.com/steam/apps/42/ss_4.jpg"}
                  ]
                }}}
                """, "42");
            Assert.NotNull(parsed);
            Assert.All(parsed!.Screenshots, shot =>
            {
                Assert.Contains("shared.fastly.steamstatic.com", shot.Thumbnail, StringComparison.Ordinal);
                Assert.Contains("shared.fastly.steamstatic.com", shot.Full, StringComparison.Ordinal);
                Assert.DoesNotContain("cdn.akamai", shot.Thumbnail, StringComparison.Ordinal);
            });

            Assert.Equal([3, 0, 1], SteamStoreDetailsCache.NeighborIndexes(0, 4));
            Assert.Equal([0, 1, 2], SteamStoreDetailsCache.NeighborIndexes(1, 4));

            await cache.PrefetchScreenshotsAsync("42", parsed.Screenshots, 1);
            Assert.True(File.Exists(cache.MediaPath("42", SteamStoreDetailsCache.ShotThumbName(1))));
            Assert.True(File.Exists(cache.MediaPath("42", SteamStoreDetailsCache.ShotFullName(2))));
            Assert.True(File.Exists(cache.MediaPath("42", SteamStoreDetailsCache.ShotThumbName(3))));
            Assert.False(File.Exists(cache.MediaPath("42", SteamStoreDetailsCache.ShotFullName(4))));
            Assert.All(handler.Urls, url => Assert.Contains("shared.fastly.steamstatic.com", url, StringComparison.Ordinal));
            Assert.DoesNotContain(handler.Urls, url => url.Contains("cdn.akamai", StringComparison.Ordinal));

            var first = handler.Urls.Count;
            var again = await cache.EnsureMediaAsync("42", parsed.Screenshots[1].Full, SteamStoreDetailsCache.ShotFullName(2));
            Assert.Equal(cache.MediaPath("42", SteamStoreDetailsCache.ShotFullName(2)), again);
            Assert.Equal(first, handler.Urls.Count);
            Assert.Equal(again, cache.ExistingMedia("42", SteamStoreDetailsCache.ShotFullName(2)));

            var corrupt = cache.MediaPath("42", "broken.jpg");
            Directory.CreateDirectory(Path.GetDirectoryName(corrupt)!);
            File.WriteAllText(corrupt, "not-an-image");
            Assert.Null(cache.ExistingMedia("42", "broken.jpg"));
            Assert.False(File.Exists(corrupt));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task SteamStoreDetailsCache_BoundsConcurrentMediaDownloads()
    {
        var root = Path.Combine(Path.GetTempPath(), "media-limit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var handler = new MediaHandler { DelayMs = 80 };
            using var http = new HttpClient(handler);
            var cache = new SteamStoreDetailsCache(root, http);
            var tasks = Enumerable.Range(1, 12)
                .Select(i => cache.EnsureMediaAsync(
                    "7",
                    "https://cdn.akamai.steamstatic.com/steam/apps/7/ss_" + i + ".jpg",
                    "shot-" + i + "-full.jpg"))
                .ToArray();
            var paths = await Task.WhenAll(tasks);
            Assert.All(paths, path => Assert.False(string.IsNullOrEmpty(path)));
            Assert.True(handler.MaxConcurrent <= SteamStoreDetailsCache.MediaDownloadLimit);
            Assert.Equal(12, handler.Urls.Count);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task SteamStoreDetailsCache_ParsesRussianDetailsAndCachesJson()
    {
        var root = Path.Combine(Path.GetTempPath(), "store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var handler = new StoreHandler();
            using var http = new HttpClient(handler);
            var cache = new SteamStoreDetailsCache(root, http);
            var details = await cache.EnsureAsync("42");
            Assert.NotNull(details);
            Assert.Equal("Коротко", details!.ShortDescription);
            Assert.Contains("Абзац", details.About);
            Assert.Equal("Studio", details.Developers[0]);
            Assert.Equal("1 Jan, 2024", details.ReleaseDate);
            Assert.Equal("Action", details.Genres[0]);
            Assert.Single(details.Screenshots);
            Assert.Single(details.Movies);
            Assert.Contains("cc=us", handler.Urls[0]);
            Assert.Contains("l=russian", handler.Urls[0]);
            Assert.True(File.Exists(cache.JsonPath("42")));
            Assert.Equal(details.ShortDescription, cache.Existing("42")!.ShortDescription);
            Assert.Single(handler.Urls);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task SteamStoreDetailsCache_ReturnsParsedDetailsWhenTheCacheWriteFails()
    {
        var root = Path.Combine(Path.GetTempPath(), "store-write-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(root, "not a directory");
        try
        {
            var handler = new StoreHandler();
            using var http = new HttpClient(handler);
            var cache = new SteamStoreDetailsCache(root, http);
            var details = await cache.EnsureAsync("42");
            Assert.NotNull(details);
            Assert.Equal("Коротко", details!.ShortDescription);
            Assert.False(File.Exists(cache.JsonPath("42")));
        }
        finally
        {
            File.Delete(root);
        }
    }

    [Fact]
    public void SteamStoreDetailsCache_RejectsInvalidJson()
    {
        Assert.Null(SteamStoreDetailsCache.Parse("[]", "42"));
        Assert.Null(SteamStoreDetailsCache.Parse("{", "42"));
        Assert.Null(SteamStoreDetailsCache.Parse("{\"42\":{\"success\":true}}", "42"));
    }

    [Fact]
    public void LibraryColumns_StayAtThreeWhenArtworkIsOn()
    {
        Assert.Equal(3, OverlayPanelWindow.LibraryColumns(true));
        Assert.Equal(4, OverlayPanelWindow.LibraryColumns(false));
    }

    private sealed class MediaHandler : HttpMessageHandler
    {
        private int _current;
        public int DelayMs { get; init; }
        public int MaxConcurrent { get; private set; }
        public List<string> Urls { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Urls)
                Urls.Add(request.RequestUri?.AbsoluteUri ?? "");
            var now = Interlocked.Increment(ref _current);
            lock (Urls)
                MaxConcurrent = Math.Max(MaxConcurrent, now);
            try
            {
                if (DelayMs > 0)
                    await Task.Delay(DelayMs, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xD9])
                };
            }
            finally
            {
                Interlocked.Decrement(ref _current);
            }
        }
    }

    private sealed class StoreHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri?.AbsoluteUri ?? "");
            const string json = """
            {"42":{"success":true,"data":{
              "short_description":"<p>Коротко</p>",
              "about_the_game":"<p>Абзац</p><ul><li>Пункт</li></ul>",
              "developers":["Studio"],
              "publishers":["Pub"],
              "release_date":{"date":"1 Jan, 2024"},
              "genres":[{"description":"Action"}],
              "screenshots":[{"path_thumbnail":"https://shared.akamai.steamstatic.com/thumb.jpg","path_full":"https://shared.akamai.steamstatic.com/full.jpg"}],
              "movies":[{"id":9,"name":"Trailer","thumbnail":"https://shared.akamai.steamstatic.com/movie.jpg","hls_h264":"https://video.akamai.steamstatic.com/movie.m3u8"}]
            }}}
            """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
