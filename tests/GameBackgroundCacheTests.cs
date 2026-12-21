using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class GameBackgroundCacheTests
{
    private const string HeaderHash = "6270c77b0729e2df0a17d660286eeddfd9169386";
    private const string BackgroundHash = "f8c6ff4bbeede978e93584310fe75cb27cdc60bd";

    [Fact]
    public async Task Ensure_UsesHashedAppDetailsPrefersFastlyAndDoesNotRefetchAMiss()
    {
        var root = Path.Combine(Path.GetTempPath(), "art-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var handler = new ArtHandler();
            using var http = new HttpClient(handler);
            var cache = new GameBackgroundCache(root, http);

            Assert.Null(await cache.EnsureAsync("42", enabled: false));
            Assert.Empty(handler.Urls);

            var path = await cache.EnsureAsync("42", enabled: true);
            Assert.Equal(Path.Combine(root, "42", "background.jpg"), path);
            Assert.True(File.Exists(path));
            Assert.Equal(GameBackgroundCache.AppDetailsUrl("42"), handler.Urls[0]);
            Assert.Contains("cc=us", handler.Urls[0]);
            Assert.Contains("l=english", handler.Urls[0]);
            Assert.Equal(GameBackgroundCache.CandidateUrls("42")[0], handler.Urls[1]);
            Assert.Contains(handler.Urls, url => url.Contains("shared.fastly", StringComparison.Ordinal) && url.Contains(BackgroundHash, StringComparison.Ordinal));
            Assert.DoesNotContain(handler.Urls, url => url.Contains("cdn.akamai.steamstatic.com", StringComparison.Ordinal));

            var again = await cache.EnsureAsync("42", enabled: true);
            Assert.Equal(path, again);
            var afterCache = handler.Urls.Count;
            Assert.Equal(path, await cache.EnsureAsync("42", enabled: true));
            Assert.Equal(afterCache, handler.Urls.Count);

            var missing = new ArtHandler { Mode = ArtHandler.Reply.NotImage };
            using var missingHttp = new HttpClient(missing);
            var empty = new GameBackgroundCache(Path.Combine(root, "miss"), missingHttp);
            Assert.Null(await empty.EnsureAsync("7", enabled: true));
            var first = missing.Urls.Count;
            Assert.True(first > 1);
            Assert.Null(await empty.EnsureAsync("7", enabled: true));
            Assert.Equal(first, missing.Urls.Count);
            Assert.False(File.Exists(empty.PathFor("7")));

            var headers = new ArtHandler();
            using var headerHttp = new HttpClient(headers);
            var headerCache = new GameBackgroundCache(Path.Combine(root, "headers"), headerHttp);
            Assert.Null(await headerCache.EnsureHeaderAsync("42", enabled: false));
            Assert.Empty(headers.Urls);
            var headerPath = await headerCache.EnsureHeaderAsync("42", enabled: true);
            Assert.Equal(Path.Combine(root, "headers", "42", "header.jpg"), headerPath);
            Assert.Contains(headers.Urls, url => url.Contains("appdetails", StringComparison.Ordinal) && url.Contains("cc=us", StringComparison.Ordinal) && url.Contains("l=english", StringComparison.Ordinal));
            Assert.Contains(headers.Urls, url => url.Contains("shared.fastly", StringComparison.Ordinal) && url.Contains(HeaderHash, StringComparison.Ordinal));
            Assert.DoesNotContain(headers.Urls, url => url.Contains("shared.akamai", StringComparison.Ordinal) && url.Contains(HeaderHash, StringComparison.Ordinal));
            var headerCount = headers.Urls.Count;
            Assert.Equal(headerPath, await headerCache.EnsureHeaderAsync("42", enabled: true));
            Assert.Equal(headerCount, headers.Urls.Count);

            var fallback = new ArtHandler { FailFastlyHeader = true };
            using var fallbackHttp = new HttpClient(fallback);
            var fallbackCache = new GameBackgroundCache(Path.Combine(root, "fallback"), fallbackHttp);
            var fallbackPath = await fallbackCache.EnsureHeaderAsync("42", enabled: true);
            Assert.Equal(Path.Combine(root, "fallback", "42", "header.jpg"), fallbackPath);
            Assert.Contains(fallback.Urls, url => url.Contains("shared.fastly", StringComparison.Ordinal) && url.Contains(HeaderHash, StringComparison.Ordinal));
            Assert.Contains(fallback.Urls, url => url.Contains("shared.akamai", StringComparison.Ordinal) && url.Contains(HeaderHash, StringComparison.Ordinal));

            var headerMiss = new ArtHandler { Mode = ArtHandler.Reply.NotImage };
            using var headerMissHttp = new HttpClient(headerMiss);
            var headerEmpty = new GameBackgroundCache(Path.Combine(root, "header-miss"), headerMissHttp);
            Assert.Null(await headerEmpty.EnsureHeaderAsync("7", enabled: true));
            var headerTries = headerMiss.Urls.Count;
            Assert.Null(await headerEmpty.EnsureHeaderAsync("7", enabled: true));
            Assert.Equal(headerTries, headerMiss.Urls.Count);
            Assert.False(File.Exists(headerEmpty.HeaderPathFor("7")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Ensure_ConvertsWebpAndKeepsWritingAfterTheWaiterCancels()
    {
        var root = Path.Combine(Path.GetTempPath(), "art-webp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var webp = ArtHandler.WebpBytes();
            Assert.True(GameBackgroundCache.IsWebp(webp, "image/webp"));
            var jpeg = GameBackgroundCache.ForBitmapImage(webp, "image/webp");
            Assert.NotNull(jpeg);
            Assert.Equal(0xFF, jpeg![0]);
            Assert.Equal(0xD8, jpeg[1]);

            var handler = new ArtHandler { Mode = ArtHandler.Reply.Webp, DelayMs = 80 };
            using var http = new HttpClient(handler);
            var cache = new GameBackgroundCache(root, http);

            using var cts = new CancellationTokenSource();
            var pending = cache.EnsureAsync("42", enabled: true, cts.Token);
            cts.Cancel();
            Assert.Null(await pending);

            string? path = null;
            for (var i = 0; i < 40 && path == null; i++)
            {
                await Task.Delay(50);
                path = cache.Existing("42");
            }

            Assert.Equal(Path.Combine(root, "42", "background.jpg"), path);
            var saved = await File.ReadAllBytesAsync(path!);
            Assert.Equal(0xFF, saved[0]);
            Assert.Equal(0xD8, saved[1]);

            var coalesced = new ArtHandler { DelayMs = 80 };
            using var coalescedHttp = new HttpClient(coalesced);
            var shared = new GameBackgroundCache(Path.Combine(root, "coalesce"), coalescedHttp);
            var first = shared.EnsureHeaderAsync("42", enabled: true);
            var second = shared.EnsureHeaderAsync("42", enabled: true);
            var paths = await Task.WhenAll(first, second);
            Assert.Equal(paths[0], paths[1]);
            Assert.Equal(1, coalesced.Urls.Count(url => url.Contains(HeaderHash, StringComparison.Ordinal) && url.Contains("shared.fastly", StringComparison.Ordinal)));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Ready_DeletesACorruptCachedImage()
    {
        var root = Path.Combine(Path.GetTempPath(), "art-corrupt-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "42");
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "background.jpg");
            File.WriteAllBytes(path, [0x00, 0x01, 0x02, 0x03]);
            using var http = new HttpClient(new ArtHandler());
            var cache = new GameBackgroundCache(root, http);
            Assert.Null(cache.Existing("42"));
            Assert.False(File.Exists(path));

            File.WriteAllBytes(path, [0xFF, 0xD8, 0xFF, 0x01]);
            Assert.Equal(path, cache.Existing("42"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Parse_ReadsEnglishAppDetailsAndMirrorsAkamaiOntoFastly()
    {
        var art = StoreArt.Parse(ArtHandler.DetailsJson("3280350"), "3280350");
        Assert.Contains(HeaderHash, art.HeaderImage);
        Assert.Contains(BackgroundHash, art.BackgroundRaw);
        Assert.Equal(
            "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/3280350/" + HeaderHash + "/header.jpg?t=1",
            GameBackgroundCache.FastlyMirror(art.HeaderImage));
        Assert.Null(GameBackgroundCache.FastlyMirror(art.Background));

        var headers = GameBackgroundCache.HeaderCandidates("3280350", art);
        Assert.Equal(GameBackgroundCache.FastlyMirror(art.HeaderImage), headers[0]);
        Assert.Equal(art.HeaderImage, headers[1]);

        var backgrounds = GameBackgroundCache.BackgroundCandidates("3280350", art);
        Assert.Contains("library_hero.jpg", backgrounds[0]);
        Assert.Equal(GameBackgroundCache.FastlyMirror(art.BackgroundRaw), backgrounds[1]);
        Assert.Equal(3, OverlayPanelWindow.LibraryColumns(true));
        Assert.Equal(4, OverlayPanelWindow.LibraryColumns(false));
    }

    private sealed class ArtHandler : HttpMessageHandler
    {
        public enum Reply { Fallback, NotImage, Webp }

        public Reply Mode { get; set; }
        public bool FailFastlyHeader { get; set; }
        public int DelayMs { get; set; }
        public List<string> Urls { get; } = new();

        public static string DetailsJson(string appId) =>
            "{\"" + appId + "\":{\"success\":true,\"data\":{" +
            "\"header_image\":\"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + appId + "/" + HeaderHash + "/header.jpg?t=1\"," +
            "\"capsule_image\":\"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + appId + "/capsule/capsule_231x87.jpg?t=1\"," +
            "\"background\":\"https://store.akamai.steamstatic.com/images/storepagebackground/app/" + appId + "?t=1\"," +
            "\"background_raw\":\"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + appId + "/" + BackgroundHash + "/page_bg_raw.jpg?t=1\"" +
            "}}}";

        public static byte[] WebpBytes() => Convert.FromBase64String(
            "UklGRjwAAABXRUJQVlA4IDAAAADQAQCdASoCAAIAAgA0JaACdLoB+AADsAD+8Oj3/yC5YXXI1/8gP+QH/ID/+PIAAAA=");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? "";
            lock (Urls)
                Urls.Add(url);
            if (DelayMs > 0)
                await Task.Delay(DelayMs, cancellationToken).ConfigureAwait(false);

            if (url.Contains("appdetails", StringComparison.Ordinal))
            {
                var appId = url.Contains("appids=", StringComparison.Ordinal)
                    ? url.Split("appids=")[1].Split('&')[0]
                    : "0";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(DetailsJson(appId), Encoding.UTF8, "application/json")
                };
            }

            if (Mode == Reply.NotImage)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<html>nope</html>")
                };
            }

            if (url.Contains("library_hero", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            if (FailFastlyHeader && url.Contains("shared.fastly", StringComparison.Ordinal) && url.Contains(HeaderHash, StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            if (Mode == Reply.Webp)
            {
                var webp = new ByteArrayContent(WebpBytes());
                webp.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/webp");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = webp };
            }

            var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0x01, 0x02, 0x03 };
            var content = new ByteArrayContent(jpeg);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }
    }
}
