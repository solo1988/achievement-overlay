using System.IO;
using System.Text.Json;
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
    public void ParseTips_ReadsAuthorDateHeartsAndText()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-healers-tips.html"));
        var tips = StrategePages.ParseTips(html);

        Assert.Equal(2, tips.Count);
        Assert.Equal("Dezganter", tips[0].Author);
        Assert.Equal("01.11.2026 в 17:06", tips[0].Date);
        Assert.Equal(4, tips[0].Hearts);
        Assert.Contains("Пропускаемый трофей!", tips[0].Text);
        Assert.Contains("новую локацию", tips[0].Text);

        Assert.Equal("Sheamus74rus", tips[1].Author);
        Assert.Equal(1, tips[1].Hearts);
        Assert.Contains("\"Лилия Плоти\"", tips[1].Text);
        Assert.Contains("[изображение]", tips[1].Text);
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
    public void IsGamePage_RejectsTheGenericCatalog()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "stratege-generic-page.html"));

        Assert.False(StrategePages.IsGamePage(html, "Phantom Blade Zero"));
    }

    [Fact]
    public void IsFresh_UsesFourteenDaysForTipsAndSevenForAMiss()
    {
        var now = DateTimeOffset.Parse("2026-12-16T12:00:00Z");
        var found = new StrategeAchievementTips
        {
            Status = "ok",
            FetchedUnix = now.AddDays(-13).ToUnixTimeSeconds(),
            Tips = new List<StrategeTip> { new() { Text = "x" } }
        };
        var stale = new StrategeAchievementTips
        {
            Status = "ok",
            FetchedUnix = now.AddDays(-15).ToUnixTimeSeconds(),
            Tips = new List<StrategeTip> { new() { Text = "x" } }
        };
        var missing = new StrategeAchievementTips
        {
            Status = "not-found",
            FetchedUnix = now.AddDays(-6).ToUnixTimeSeconds()
        };
        var missingOld = new StrategeAchievementTips
        {
            Status = "not-found",
            FetchedUnix = now.AddDays(-8).ToUnixTimeSeconds()
        };

        Assert.True(StrategePages.IsFresh(found, now));
        Assert.False(StrategePages.IsFresh(stale, now));
        Assert.True(StrategePages.IsFresh(missing, now));
        Assert.False(StrategePages.IsFresh(missingOld, now));
    }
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
