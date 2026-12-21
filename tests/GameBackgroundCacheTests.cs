using System.IO;
using System.Net;
using System.Net.Http;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class GameBackgroundCacheTests
{
    [Fact]
    public async Task Ensure_FallsBackCachesAndDoesNotRefetchAMiss()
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
            Assert.Equal(handler.Urls[0], GameBackgroundCache.CandidateUrls("42")[0]);
            Assert.Equal(handler.Urls[1], GameBackgroundCache.CandidateUrls("42")[1]);
            Assert.Equal(2, handler.Urls.Count);

            var again = await cache.EnsureAsync("42", enabled: true);
            Assert.Equal(path, again);
            Assert.Equal(2, handler.Urls.Count);

            var missing = new ArtHandler { Mode = ArtHandler.Reply.NotImage };
            using var missingHttp = new HttpClient(missing);
            var empty = new GameBackgroundCache(Path.Combine(root, "miss"), missingHttp);
            Assert.Null(await empty.EnsureAsync("7", enabled: true));
            var first = missing.Urls.Count;
            Assert.Equal(GameBackgroundCache.CandidateUrls("7").Count, first);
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
            Assert.Equal(GameBackgroundCache.HeaderUrls("42")[0], headers.Urls[0]);
            Assert.Single(headers.Urls);
            Assert.Equal(headerPath, await headerCache.EnsureHeaderAsync("42", enabled: true));
            Assert.Single(headers.Urls);

            var fallback = new ArtHandler { FailFastlyHeader = true };
            using var fallbackHttp = new HttpClient(fallback);
            var fallbackCache = new GameBackgroundCache(Path.Combine(root, "fallback"), fallbackHttp);
            var fallbackPath = await fallbackCache.EnsureHeaderAsync("42", enabled: true);
            Assert.Equal(Path.Combine(root, "fallback", "42", "header.jpg"), fallbackPath);
            Assert.Equal(GameBackgroundCache.HeaderUrls("42"), fallback.Urls);

            var headerMiss = new ArtHandler { Mode = ArtHandler.Reply.NotImage };
            using var headerMissHttp = new HttpClient(headerMiss);
            var headerEmpty = new GameBackgroundCache(Path.Combine(root, "header-miss"), headerMissHttp);
            Assert.Null(await headerEmpty.EnsureHeaderAsync("7", enabled: true));
            var headerTries = headerMiss.Urls.Count;
            Assert.Equal(GameBackgroundCache.HeaderUrls("7").Count, headerTries);
            Assert.Null(await headerEmpty.EnsureHeaderAsync("7", enabled: true));
            Assert.Equal(headerTries, headerMiss.Urls.Count);
            Assert.False(File.Exists(headerEmpty.HeaderPathFor("7")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private sealed class ArtHandler : HttpMessageHandler
    {
        public enum Reply { Fallback, NotImage }

        public Reply Mode { get; set; }
        public bool FailFastlyHeader { get; set; }
        public List<string> Urls { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? "";
            Urls.Add(url);
            if (Mode == Reply.NotImage)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<html>nope</html>")
                });
            }

            if (url.Contains("shared.fastly", StringComparison.Ordinal) && url.Contains("library_hero", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            if (FailFastlyHeader && url.Contains("shared.fastly", StringComparison.Ordinal) && url.Contains("header.jpg", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0x01, 0x02, 0x03 };
            var content = new ByteArrayContent(jpeg);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
