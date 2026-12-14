using System.IO;
using Xunit;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace AchievementOverlay.Tests;

public class AchievementSyncTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "overlay-sync-" + Guid.NewGuid().ToString("N"));

    public AchievementSyncTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }

    [Fact]
    public void ObtainedTime_AddsTheOffsetInHours()
    {
        Assert.Equal(1_700_010_800, AchievementSync.ObtainedTime(1_700_000_000, 3));
        Assert.Equal(1_700_000_000, AchievementSync.ObtainedTime(1_700_000_000, 0));
        Assert.Equal(1_699_989_200, AchievementSync.ObtainedTime(1_700_000_000, -3));
    }

    [Fact]
    public async Task Send_PostsTheOldListenerShape_AndDoesNotRepeatASuccess()
    {
        var transport = new ScriptedTransport();
        var path = Path.Combine(_dir, "queue.json");
        var settings = new AchievementSyncSettings(true, "https://example.test/api/update_achievement", 7, 3);
        var service = NewService(transport, path, () => settings);

        await service.SendNewAsync("10", "ACH_WIN", 1_700_000_000);

        var call = Assert.Single(transport.Calls);
        Assert.Equal("https://example.test/api/update_achievement", call.Url);
        var body = JsonNode.Parse(call.Body)!;
        Assert.Equal(10, body["appid"]!.GetValue<int>());
        Assert.Equal("ACH_WIN", body["achievement_name"]!.GetValue<string>());
        Assert.Equal(1_700_010_800, body["obtained_time"]!.GetValue<long>());
        Assert.Equal(7, body["user_id"]!.GetValue<int>());
        Assert.Null(body["achievementName"]);
        Assert.Null(body["userId"]);

        await service.SendNewAsync("10", "ACH_WIN", 1_700_000_100);
        Assert.Single(transport.Calls);

        var restarted = NewService(transport, path, () => settings);
        await restarted.SendNewAsync("10", "ACH_WIN", 1_700_000_100);
        Assert.Single(transport.Calls);
    }

    [Fact]
    public async Task Send_RetriesAFailureThenFlushesItLater()
    {
        var transport = new ScriptedTransport { Failure = new HttpRequestException("down") };
        var path = Path.Combine(_dir, "retry.json");
        var settings = new AchievementSyncSettings(true, "https://example.test/hook", 4, 3);
        var service = NewService(transport, path, () => settings, attempts: 2);

        await service.SendNewAsync("15", "ACH_COLLECT", 1_700_000_000);
        Assert.Equal(2, transport.Calls.Count);

        transport.Failure = null;
        await service.FlushAsync();
        Assert.Equal(3, transport.Calls.Count);

        await service.SendNewAsync("15", "ACH_COLLECT", 1_700_000_000);
        Assert.Equal(3, transport.Calls.Count);
    }

    [Fact]
    public async Task Send_KeepsNon200ForALaterFlush()
    {
        var transport = new ScriptedTransport { Status = 503 };
        var path = Path.Combine(_dir, "status.json");
        var enabled = true;
        var service = NewService(transport, path, () => new AchievementSyncSettings(enabled, AppDefaults.RemoteSyncEndpoint, 1, 0), attempts: 1);

        await service.SendNewAsync("8", "ACH_FAIL", 50);
        Assert.Single(transport.Calls);

        enabled = false;
        await service.FlushAsync();
        Assert.Single(transport.Calls);

        enabled = true;
        transport.Status = 200;
        await service.FlushAsync();
        Assert.Equal(2, transport.Calls.Count);
        var body = JsonNode.Parse(transport.Calls[1].Body)!;
        Assert.Equal(50, body["obtained_time"]!.GetValue<long>());
    }

    [Fact]
    public async Task Send_DisabledOrUnusable_DoesNotPost()
    {
        var transport = new ScriptedTransport();
        var path = Path.Combine(_dir, "off.json");
        var service = NewService(transport, path, () => new AchievementSyncSettings(false, AppDefaults.RemoteSyncEndpoint, 1, 3));

        await service.SendNewAsync("10", "ACH_WIN", 1);
        await service.SendNewAsync("nope", "ACH_WIN", 1);
        await service.SendNewAsync("10", "  ", 1);

        Assert.Empty(transport.Calls);
        Assert.False(File.Exists(path));
    }

    private static AchievementSyncService NewService(
        ScriptedTransport transport, string path, Func<AchievementSyncSettings> settings, int attempts = 1) =>
        new(settings, transport, path, _ => TimeSpan.Zero, attempts);

    private sealed class ScriptedTransport : IAchievementSyncTransport
    {
        public List<(string Url, string Body)> Calls { get; } = new();
        public Exception? Failure { get; set; }
        public int Status { get; set; } = 200;

        public Task<int> PostAsync(string endpoint, string json, CancellationToken cancellationToken)
        {
            Calls.Add((endpoint, json));
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure != null)
                throw Failure;
            return Task.FromResult(Status);
        }
    }
}
