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
            Assert.Equal(StrategeGameTips.CurrentSchema, loaded.Schema);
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
