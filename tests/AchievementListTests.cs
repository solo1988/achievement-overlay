using System.IO;
using Xunit;

namespace AchievementOverlay.Tests;

public class AchievementCatalogTests
{
    private const string Schema = """
        [
          {"name": "WIN", "displayName": {"english": "Winner"}, "description": {"english": "Win a match"}},
          {"name": "COLLECT", "displayName": "Collector", "description": "Collect things"},
          {"name": "001", "displayName": {"english": "Padded"}, "description": {"english": "Folded name"}}
        ]
        """;

    private const string Unlocks = """
        {
          "WIN": {"earned": true, "earned_time": 1700000000},
          "COLLECT": {"earned": false, "earned_time": 0, "progress": 37, "max_progress": 100},
          "1": {"earned": true, "earned_time": 1700000002},
          "EXTRA": {"earned": true, "earned_time": 1700000003, "displayName": "Extra", "description": "Inlined"}
        }
        """;

    [Fact]
    public void Build_MergesSchemaOrderProgressAndInlineExtras()
    {
        var list = Build(Schema, Unlocks);

        // Obtained, newest first, then anything still locked.
        Assert.Equal(new[] { "EXTRA", "1", "WIN", "COLLECT" }, list.Achievements.Select(row => row.ApiName));

        var win = list.Achievements.Single(row => row.ApiName == "WIN");
        Assert.Equal("Winner", win.DisplayName);
        Assert.Equal("Win a match", win.Description);
        Assert.True(win.Earned);
        Assert.Equal(1700000000, win.EarnedTime);
        Assert.False(win.HasProgress);

        var collect = list.Achievements.Single(row => row.ApiName == "COLLECT");
        Assert.Equal("Collector", collect.DisplayName);
        Assert.False(collect.Earned);
        Assert.Equal(0, collect.EarnedTime);
        Assert.True(collect.HasProgress);
        Assert.Equal(37, collect.Progress);
        Assert.Equal(100, collect.MaxProgress);
        Assert.Equal("37/100", AchievementCatalog.FormatDetail(collect));

        var padded = list.Achievements.Single(row => row.ApiName == "1");
        Assert.Equal("Padded", padded.DisplayName);
        Assert.True(padded.Earned);

        var extra = list.Achievements.Single(row => row.ApiName == "EXTRA");
        Assert.Equal("Extra", extra.DisplayName);
        Assert.Equal("Inlined", extra.Description);
        Assert.True(extra.Earned);

        Assert.Equal("Получено 3 из 4 (75%)", list.Summary);
    }

    [Fact]
    public void Build_AmbiguousFold_DoesNotAttachEitherSchemaEntry()
    {
        const string schema = """
            [
              {"name": "001", "displayName": "First"},
              {"name": "0001", "displayName": "Second"}
            ]
            """;
        const string unlocks = """
            { "1": {"earned": true, "earned_time": 10, "displayName": "From the file"} }
            """;

        var list = Build(schema, unlocks);

        Assert.Equal(3, list.TotalCount);
        Assert.True(list.Achievements[0].Earned);
        Assert.All(list.Achievements.Skip(1), row => Assert.False(row.Earned));
        var extra = list.Achievements[0];
        Assert.Equal("1", extra.ApiName);
        Assert.Equal("From the file", extra.DisplayName);
        Assert.True(extra.Earned);
    }

    [Fact]
    public void FilterAndQuery_NarrowTheList()
    {
        var list = Build(Schema, Unlocks);

        Assert.Equal(3, AchievementCatalog.Filter(list.Achievements, AchievementVisibility.Obtained).Count);
        Assert.Single(AchievementCatalog.Filter(list.Achievements, AchievementVisibility.NotObtained));
        Assert.True(AchievementCatalog.MatchesQuery("Demo", "10", " dem "));
        Assert.True(AchievementCatalog.MatchesQuery("Demo", "10", "10"));
        Assert.False(AchievementCatalog.MatchesQuery("Demo", "10", "other"));
    }

    [Fact]
    public void SortGames_PutsTheMostRecentlyPlayedFirst_ThenName()
    {
        GameAchievementList Game(string appId, string name, long lastPlayed) => new()
        {
            AppId = appId,
            GameName = name,
            LastPlayedUtc = lastPlayed,
            Achievements = []
        };

        var sorted = AchievementCatalog.SortGames(new[]
        {
            Game("2", "Zulu", 100),
            Game("3", "Alpha", 0),
            Game("1", "Middle", 500),
            Game("4", "Beta", 0)
        });

        Assert.Equal(new[] { "1", "2", "3", "4" }, sorted.Select(game => game.AppId));
    }

    [Fact]
    public void FormatSummary_RoundsHalfAwayFromZero()
    {
        Assert.Equal("Получено 0 из 0 (0%)", AchievementCatalog.FormatSummary(0, 0));
        Assert.Equal("Получено 1 из 3 (33%)", AchievementCatalog.FormatSummary(1, 3));
        Assert.Equal("Получено 2 из 3 (67%)", AchievementCatalog.FormatSummary(2, 3));
    }

    [Fact]
    public void FormatDetail_IncludesLocalDateAndProgress()
    {
        var row = new AchievementRow
        {
            ApiName = "BOTH",
            DisplayName = "Both",
            Description = "",
            Earned = true,
            EarnedTime = 1700000000,
            Progress = 1,
            MaxProgress = 2,
            HasProgress = true
        };

        var date = DateTimeOffset.FromUnixTimeSeconds(1700000000).LocalDateTime.ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal($"{date} · 1/2", AchievementCatalog.FormatDetail(row));
    }

    private static GameAchievementList Build(string schema, string unlocks)
    {
        var definitions = AchievementMetadata.ParseDefinitions(schema);
        var states = AchievementMetadata.ParseUnlockStates(unlocks);
        return AchievementCatalog.Build("10", "Demo", definitions, states, "", "english");
    }
}

public class AchievementLibraryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "overlay-lists-" + Guid.NewGuid().ToString("N"));

    public AchievementLibraryTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, true);
    }

    [Fact]
    public void Load_ReadsSchemaGamesAndUnlockOnlyGames()
    {
        var schemaDir = Path.Combine(_root, "Demo", "steam_settings");
        Directory.CreateDirectory(schemaDir);
        File.WriteAllText(Path.Combine(schemaDir, "achievements.json"), """
            [
              {"name": "WIN", "displayName": {"english": "Winner"}, "description": {"english": "Win"}},
              {"name": "LOCKED", "displayName": "Locked", "description": "Not yet"}
            ]
            """);

        var bareDir = Path.Combine(_root, "Bare", "steam_settings");
        Directory.CreateDirectory(bareDir);
        File.WriteAllText(Path.Combine(bareDir, "achievements.json"), """
            [{"name": "ONLY", "displayName": "Schema only", "description": "No save yet"}]
            """);

        var saves = Path.Combine(_root, "saves");
        Directory.CreateDirectory(Path.Combine(saves, "10"));
        File.WriteAllText(Path.Combine(saves, "10", "achievements.json"), """
            {"WIN": {"earned": true, "earned_time": 1700000000}}
            """);
        Directory.CreateDirectory(Path.Combine(saves, "20"));
        File.WriteAllText(Path.Combine(saves, "20", "achievements.json"), """
            {"BONUS": {"earned": true, "earned_time": 1700000001, "displayName": "Bonus", "description": "Extra", "progress": 1, "max_progress": 4}}
            """);
        Directory.CreateDirectory(Path.Combine(saves, "settings"));
        File.WriteAllText(Path.Combine(saves, "settings", "achievements.json"), """{"NOPE": {"earned": true, "earned_time": 1}}""");
        Directory.CreateDirectory(Path.Combine(saves, "30"));
        File.WriteAllText(Path.Combine(saves, "30", "achievements.json"), "{}");

        var games = new[]
        {
            new GameInfo
            {
                AppId = "10",
                GameName = "Demo",
                MetadataPath = Path.Combine(schemaDir, "achievements.json"),
                SettingsDirs = new[] { schemaDir }
            },
            new GameInfo
            {
                AppId = "99",
                GameName = "Bare",
                MetadataPath = Path.Combine(bareDir, "achievements.json"),
                SettingsDirs = new[] { bareDir }
            }
        };

        var lists = AchievementLibrary.Load(games, new[] { saves }, "english");

        // 20 was unlocked later than 10; Bare has no unlock and sorts last.
        Assert.Equal(new[] { "20", "10", "99" }, lists.Select(list => list.AppId));
        var demo = lists.Single(list => list.AppId == "10");
        Assert.Equal("Получено 1 из 2 (50%)", demo.Summary);
        Assert.Equal("Winner", demo.Achievements[0].DisplayName);
        Assert.True(demo.Achievements[0].Earned);
        Assert.False(demo.Achievements[1].Earned);

        var bonus = lists.Single(list => list.AppId == "20");
        Assert.Equal("Bonus", bonus.Achievements[0].DisplayName);
        Assert.True(bonus.Achievements[0].Earned);
        Assert.Equal(1, bonus.Achievements[0].Progress);
        Assert.Equal(4, bonus.Achievements[0].MaxProgress);
        // The date is local, so the assertion only pins the progress half of the line.
        Assert.EndsWith("1/4", AchievementCatalog.FormatDetail(bonus.Achievements[0]));

        var one = AchievementLibrary.LoadOne("10", games, new[] { saves }, "english");
        Assert.NotNull(one);
        Assert.Equal("Demo", one.GameName);
        Assert.Equal(2, one.TotalCount);
    }
}

public class RunningGameTests
{
    private static readonly KnownInstall[] Installs =
    {
        new("10", @"C:\Games\Demo"),
        new("11", @"C:\Games\Demo\Mod"),
        new("12", @"C:\Games\Demolition")
    };

    [Fact]
    public void InstallRoot_UsesTheNamedGameFolder()
    {
        var root = RunningGame.InstallRoot("Aphelion", @"C:\Games\Aphelion\bin\steam_settings\achievements.json");
        Assert.Equal(@"C:\Games\Aphelion", root);
    }

    [Fact]
    public void InstallRoot_FallsBackToTheFolderAboveSteamSettings()
    {
        var root = RunningGame.InstallRoot("Missing", @"C:\Games\Aphelion\bin\steam_settings\achievements.json");
        Assert.Equal(@"C:\Games\Aphelion\bin", root);
    }

    [Fact]
    public void Choose_ForegroundBeatsANewerFile()
    {
        var choice = RunningGame.Choose(
            @"C:\Games\Demo\game.exe",
            new[] { @"C:\Games\Demolition\game.exe" },
            Installs,
            "12",
            new[] { new UnlockStamp("12", DateTime.UtcNow) });

        Assert.Equal("10", choice.AppId);
        Assert.Equal(RunningGameHow.Foreground, choice.How);
    }

    [Fact]
    public void Choose_DeepestInstallWinsAndAPrefixDoesNotMatch()
    {
        Assert.Equal("11", RunningGame.MatchInstall(@"C:\Games\Demo\Mod\game.exe", Installs));
        Assert.Equal("12", RunningGame.MatchInstall(@"C:\Games\Demolition\game.exe", Installs));
        Assert.Null(RunningGame.MatchInstall(@"C:\Other\game.exe", Installs));
    }

    [Fact]
    public void Choose_RunningProcessWhenTheForegroundIsNotAGame()
    {
        var choice = RunningGame.Choose(
            @"C:\Windows\explorer.exe",
            new[] { @"C:\Games\Demolition\bin\game.exe" },
            Installs,
            null,
            Array.Empty<UnlockStamp>());

        Assert.Equal("12", choice.AppId);
        Assert.Equal(RunningGameHow.RunningProcess, choice.How);
    }

    [Fact]
    public void Choose_SeveralRunningGames_PreferTheNewestUnlockFile()
    {
        var choice = RunningGame.Choose(
            null,
            new[] { @"C:\Games\Demo\game.exe", @"C:\Games\Demolition\game.exe" },
            Installs,
            null,
            new[]
            {
                new UnlockStamp("10", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                new UnlockStamp("12", new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc))
            });

        Assert.Equal("12", choice.AppId);
        Assert.Equal(RunningGameHow.RunningProcess, choice.How);
    }

    [Fact]
    public void Choose_LastActiveThenNewestFileThenNothing()
    {
        var stamps = new[]
        {
            new UnlockStamp("10", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
            new UnlockStamp("12", new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc))
        };

        var active = RunningGame.Choose(null, null, Installs, "10", stamps);
        Assert.Equal("10", active.AppId);
        Assert.Equal(RunningGameHow.LastActive, active.How);

        var unknown = RunningGame.Choose(null, null, Installs, "999", stamps);
        Assert.Equal("12", unknown.AppId);
        Assert.Equal(RunningGameHow.NewestFile, unknown.How);

        var none = RunningGame.Choose(null, null, Array.Empty<KnownInstall>(), null, Array.Empty<UnlockStamp>());
        Assert.Null(none.AppId);
        Assert.Equal(RunningGameHow.None, none.How);
    }

    [Fact]
    public void ChooseRunning_DoesNotMistakeALastUnlockFileForARunningGame()
    {
        var stamps = new[]
        {
            new UnlockStamp("10", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
            new UnlockStamp("12", new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc))
        };

        var none = RunningGame.ChooseRunning(null, null, Installs, stamps);
        Assert.Null(none.AppId);
        Assert.Equal(RunningGameHow.None, none.How);

        var foreground = RunningGame.ChooseRunning(
            @"C:\Games\Demo\game.exe",
            new[] { @"C:\Games\Demolition\game.exe" },
            Installs,
            stamps);
        Assert.Equal("10", foreground.AppId);
        Assert.Equal(RunningGameHow.Foreground, foreground.How);

        var running = RunningGame.ChooseRunning(
            @"C:\Windows\explorer.exe",
            new[] { @"C:\Games\Demolition\game.exe" },
            Installs,
            stamps);
        Assert.Equal("12", running.AppId);
        Assert.Equal(RunningGameHow.RunningProcess, running.How);
    }
}

public class ShortcutRulesTests
{
    [Fact]
    public void Clash_RejectsTheSameCombinationAndAllowsBlanks()
    {
        using (UiText.OverrideLanguage("en"))
        {
            Assert.Null(ShortcutRules.Clash("Ctrl+Shift+H", "Ctrl+Shift+J", "Ctrl+Shift+G"));
            Assert.Null(ShortcutRules.Clash("", "", ""));

            var message = ShortcutRules.Clash("Ctrl+Shift+J", "ctrl+shift+j", "Ctrl+Shift+G");
            Assert.NotNull(message);
            Assert.Contains("recent achievements", message);
            Assert.Contains("current game", message);
        }

        using (UiText.OverrideLanguage("ru"))
            Assert.Contains("недавние достижения", ShortcutRules.Clash("Ctrl+Shift+J", "Ctrl+Shift+J", ""));
    }
}
