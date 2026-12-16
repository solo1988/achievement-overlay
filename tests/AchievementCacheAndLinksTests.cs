using System.Drawing;
using System.IO;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class AchievementSchemaCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ach-cache-" + Guid.NewGuid().ToString("N"));

    public AchievementSchemaCacheTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, true);
    }

    [Fact]
    public void Remember_CopiesTextAndBothIcons_AndSurvivesTheGameFolder()
    {
        var schemaDir = Path.Combine(_root, "Game", "steam_settings");
        var images = Path.Combine(schemaDir, "achievement_images");
        Directory.CreateDirectory(images);
        File.WriteAllBytes(Path.Combine(images, "WIN.jpg"), new byte[] { 1, 2, 3 });
        File.WriteAllBytes(Path.Combine(images, "WIN_gray.jpg"), new byte[] { 4, 5 });
        File.WriteAllBytes(Path.Combine(images, "LOCK.jpg"), new byte[] { 6 });
        File.WriteAllBytes(Path.Combine(images, "LOCK_gray.jpg"), new byte[] { 7, 8, 9 });
        var schemaPath = Path.Combine(schemaDir, "achievements.json");
        File.WriteAllText(schemaPath, """
            [
              {"name": "WIN", "displayName": {"english": "Winner", "russian": "Победитель"}, "description": {"english": "Win the round", "russian": "Выиграть раунд"}, "icon": "achievement_images/WIN.jpg", "icongray": "achievement_images/WIN_gray.jpg"},
              {"name": "LOCK", "displayName": "Locked", "description": "Not yet", "icon": "LOCK.jpg", "icon_gray": "LOCK_gray.jpg"}
            ]
            """);

        var game = new GameInfo
        {
            AppId = "220",
            GameName = "Demo",
            MetadataPath = schemaPath,
            SettingsDirs = new[] { schemaDir }
        };
        var cache = new AchievementSchemaCache(Path.Combine(_root, "cache"));
        var (definitions, dir) = AchievementSchemas.For("220", game, cache);

        Assert.NotNull(definitions);
        Assert.Equal(schemaDir, dir);
        Assert.True(File.Exists(Path.Combine(cache.DirectoryFor("220"), "icons", "WIN.jpg")));
        Assert.True(File.Exists(Path.Combine(cache.DirectoryFor("220"), "icons", "WIN_gray.jpg")));
        Assert.True(File.Exists(Path.Combine(cache.DirectoryFor("220"), "icons", "LOCK_gray.jpg")));

        Directory.Delete(Path.Combine(_root, "Game"), true);

        var saves = Path.Combine(_root, "saves");
        Directory.CreateDirectory(Path.Combine(saves, "220"));
        File.WriteAllText(Path.Combine(saves, "220", "achievements.json"), """
            {"WIN": {"earned": true, "earned_time": 1700000000}}
            """);

        var lists = AchievementLibrary.Load(Array.Empty<GameInfo>(), new[] { saves }, "russian", cache);
        var list = Assert.Single(lists);
        Assert.Equal("220", list.AppId);
        var won = list.Achievements.Single(row => row.ApiName == "WIN");
        var locked = list.Achievements.Single(row => row.ApiName == "LOCK");
        Assert.Equal("Победитель", won.DisplayName);
        Assert.Equal("Выиграть раунд", won.Description);
        Assert.True(won.Earned);
        Assert.False(locked.Earned);
        Assert.Equal("Locked", locked.DisplayName);
        Assert.NotNull(won.IconPath);
        Assert.NotNull(locked.IconGrayPath);
        Assert.True(File.Exists(won.IconPath));
        Assert.True(File.Exists(locked.IconGrayPath));
        Assert.Equal(won.IconPath, AchievementRowView.ChooseIconPath(won));
        Assert.Equal(locked.IconGrayPath, AchievementRowView.ChooseIconPath(locked));

        var gamesDir = Path.Combine(_root, "empty-games");
        Directory.CreateDirectory(gamesDir);
        var gameCache = new GameCache(new[] { gamesDir });
        gameCache.ScanAll();
        var resolved = AchievementMetadata.Resolve(
            gameCache, "220", "WIN", null, "russian", cache);
        Assert.NotNull(resolved);
        Assert.Equal("Победитель", resolved.DisplayName);
        Assert.NotNull(resolved.IconPath);
        Assert.True(File.Exists(resolved.IconPath));
    }

    [Fact]
    public void Remember_DoesNotCopyAgainWhenTheSchemaIsUnchanged()
    {
        var schemaDir = Path.Combine(_root, "settings");
        Directory.CreateDirectory(schemaDir);
        var schemaPath = Path.Combine(schemaDir, "achievements.json");
        File.WriteAllText(schemaPath, """[{"name": "A", "displayName": "One", "description": "d", "icon": "a.png"}]""");
        File.WriteAllBytes(Path.Combine(schemaDir, "a.png"), new byte[] { 1 });

        var cache = new AchievementSchemaCache(Path.Combine(_root, "cache"));
        var game = new GameInfo
        {
            AppId = "10",
            GameName = "G",
            MetadataPath = schemaPath,
            SettingsDirs = new[] { schemaDir }
        };
        AchievementSchemas.For("10", game, cache);
        var written = File.GetLastWriteTimeUtc(Path.Combine(cache.DirectoryFor("10"), "achievements.json"));

        AchievementSchemas.For("10", game, cache);

        Assert.Equal(written, File.GetLastWriteTimeUtc(Path.Combine(cache.DirectoryFor("10"), "achievements.json")));
    }
}

public class AchievementLinksTests
{
    [Fact]
    public void YouTube_EncodesTheGameAndTheAchievement()
    {
        var url = AchievementLinks.YouTube("Half-Life 2", "City 17");

        Assert.Equal(
            "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString("Half-Life 2 City 17 achievement"),
            url);
        Assert.Contains("Half-Life%202", url);
    }

    [Fact]
    public void SteamGuides_EncodesTheDisplayNameAndKeepsTheAppId()
    {
        var url = AchievementLinks.SteamGuides("220", "Город 17");

        Assert.StartsWith("https://steamcommunity.com/app/220/guides/?searchText=", url);
        Assert.EndsWith(Uri.EscapeDataString("Город 17"), url);
    }
}

public class UnlockScreenshotTests
{
    [Fact]
    public void ShouldCapture_OnlyWhenAnAchievementBecomesEarned()
    {
        Assert.True(UnlockScreenshot.ShouldCapture(alreadyRecordedAsEarned: false, nowEarned: true));
        // Already on disk at startup: the watcher seeds it and does not treat it as new.
        Assert.False(UnlockScreenshot.ShouldCapture(alreadyRecordedAsEarned: true, nowEarned: true));
        // A progress tick, including one that reaches the maximum, is still unearned.
        Assert.False(UnlockScreenshot.ShouldCapture(alreadyRecordedAsEarned: false, nowEarned: false));
    }

    [Fact]
    public void FilePath_UsesTheLocalStampAndDropsIllegalCharacters()
    {
        var when = new DateTime(2026, 3, 4, 15, 6, 7);
        var path = UnlockScreenshot.FilePath("Shots", "Half/Life", "City/17", when);

        Assert.Equal("Half_Life", Path.GetFileName(Path.GetDirectoryName(path)));
        Assert.Equal("2026-03-04_15-06-07_City_17.png", Path.GetFileName(path));
    }

    [Fact]
    public void MonitorContaining_PicksTheScreenUnderTheWindow()
    {
        var primary = new Rectangle(0, 0, 1920, 1080);
        var second = new Rectangle(1920, 0, 1600, 900);
        var window = new Rectangle(2100, 40, 800, 600);

        var chosen = UnlockScreenshot.MonitorContaining(window, new[] { primary, second }, primary);

        Assert.Equal(second, chosen);
        Assert.Equal(primary, UnlockScreenshot.MonitorContaining(Rectangle.Empty, new[] { primary, second }, primary));
    }
}
