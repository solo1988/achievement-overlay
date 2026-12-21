using System.IO;
using Xunit;
using System.Net;
using System.Net.Http;
using System.Text;

namespace AchievementOverlay.Tests;

public class SteamGameNameTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "overlay-names-" + Guid.NewGuid().ToString("N"));

    public SteamGameNameTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }

    [Fact]
    public void ParseName_ReadsTheOfficialTitle()
    {
        const string json = """{"570":{"success":true,"data":{"name":"Dota 2","type":"game"}}}""";

        Assert.Equal("Dota 2", SteamStoreNames.ParseName(json, "570"));
    }

    [Fact]
    public void ParseName_FailedOrMissing_ReturnsNull()
    {
        Assert.Null(SteamStoreNames.ParseName("""{"570":{"success":false}}""", "570"));
        Assert.Null(SteamStoreNames.ParseName("""{"570":{"success":true,"data":{}}}""", "570"));
        Assert.Null(SteamStoreNames.ParseName("not json", "570"));
    }

    [Fact]
    public void Resolve_UsesTheCachedNameAndFallsBackOtherwise()
    {
        var path = Path.Combine(_dir, "game-names.json");
        File.WriteAllText(path, """{"570":"Dota 2"}""");

        using var cache = new SteamGameNameCache(path, online: false);

        Assert.Equal("Dota 2", cache.Resolve("570", "folder"));
        Assert.Equal("folder", cache.Resolve("730", "folder"));
    }

    [Fact]
    public async Task FetchMissing_StoresTheStoreNameAndSkipsAFailure()
    {
        var path = Path.Combine(_dir, "game-names.json");
        var handler = new ScriptedStore();
        using var cache = new SteamGameNameCache(path, handler);

        var learned = await cache.FetchMissingAsync(new[] { "570", "1", "nope" });

        Assert.Equal("Dota 2", learned["570"]);
        Assert.False(learned.ContainsKey("1"));
        Assert.Contains(handler.Urls, url => url.Contains("appids=570", StringComparison.Ordinal) && url.Contains("cc=us", StringComparison.Ordinal) && url.Contains("l=english", StringComparison.Ordinal));

        using var again = new SteamGameNameCache(path, online: false);
        Assert.Equal("Dota 2", again.Resolve("570", "folder"));
        Assert.Equal("folder", again.Resolve("1", "folder"));

        handler.Urls.Clear();
        var second = await cache.FetchMissingAsync(new[] { "570" });
        Assert.Empty(second);
        Assert.Empty(handler.Urls);
    }

    [Fact]
    public void Apply_RenamesFromTheCacheAndKeepsTheRest()
    {
        var games = new[]
        {
            new GameAchievementList
            {
                AppId = "570",
                GameName = "dota_folder",
                Achievements = Array.Empty<AchievementRow>()
            },
            new GameAchievementList
            {
                AppId = "730",
                GameName = "cs_folder",
                Achievements = Array.Empty<AchievementRow>()
            }
        };

        var named = SteamStoreNames.Apply(games, new Dictionary<string, string> { ["570"] = "Dota 2" });

        Assert.Equal("Dota 2", named.Single(game => game.AppId == "570").GameName);
        Assert.Equal("cs_folder", named.Single(game => game.AppId == "730").GameName);
    }

    private sealed class ScriptedStore : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();
        private readonly object _gate = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.ToString() ?? "";
            lock (_gate)
                Urls.Add(url);
            var body = url.Contains("appids=570", StringComparison.Ordinal)
                ? """{"570":{"success":true,"data":{"name":"Dota 2"}}}"""
                : """{"1":{"success":false}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }
}
