namespace AchievementOverlay;

/// <summary>Which achievements a list is willing to show. The all-games window's filter.</summary>
public enum AchievementVisibility
{
    All,
    Obtained,
    NotObtained
}

/// <summary>
/// One achievement as the list windows show it. Text comes from
/// <see cref="AchievementMetadata.ResolvePreferringSchema"/>, so a row cannot disagree with the
/// popup about a name or a description.
/// </summary>
public sealed class AchievementRow
{
    public required string ApiName { get; init; }
    public required string DisplayName { get; init; }
    public string EnglishName { get; init; } = "";
    public required string Description { get; init; }
    public string? IconPath { get; init; }
    public string? IconGrayPath { get; init; }
    public required bool Earned { get; init; }
    public required long EarnedTime { get; init; }
    public required long Progress { get; init; }
    public required long MaxProgress { get; init; }
    public required bool HasProgress { get; init; }
}

/// <summary>Every achievement the app can show for one game, plus the count the header prints.</summary>
public sealed class GameAchievementList
{
    public required string AppId { get; init; }
    public required string GameName { get; init; }
    public required IReadOnlyList<AchievementRow> Achievements { get; init; }

    public int EarnedCount => Achievements.Count(row => row.Earned);
    public int TotalCount => Achievements.Count;
    public bool HasUnlocks => Achievements.Any(row => row.Earned);
    public long MostRecentUnlock => HasUnlocks ? Achievements.Where(row => row.Earned).Max(row => row.EarnedTime) : 0;
    public long LastPlayedUtc { get; init; }
    public string Summary => AchievementCatalog.FormatSummary(EarnedCount, TotalCount);
    public string ListDetail => $"{Summary} · {AppId}";

    public GameAchievementList WithName(string name) => new()
    {
        AppId = AppId,
        GameName = string.IsNullOrWhiteSpace(name) ? GameName : name.Trim(),
        Achievements = Achievements,
        LastPlayedUtc = LastPlayedUtc
    };

    public GameAchievementList WithLastPlayed(long utc) => new()
    {
        AppId = AppId,
        GameName = GameName,
        Achievements = Achievements,
        LastPlayedUtc = utc
    };
}

/// <summary>
/// Builds the achievement list for one game from the two files that describe it. Schema order is
/// kept — that is the order Steam published — and an unlock the schema does not name is appended,
/// which is how a self-describing file with no steam_settings still produces a list.
/// </summary>
public static class AchievementCatalog
{
    public static GameAchievementList Build(
        string appId,
        string gameName,
        IEnumerable<AchievementDefinition>? definitions,
        IReadOnlyDictionary<string, AchievementUnlockState>? states,
        string metadataDir,
        string language)
    {
        var defs = definitions?.ToList() ?? new List<AchievementDefinition>();
        var remaining = new Dictionary<string, AchievementUnlockState>(StringComparer.Ordinal);
        if (states != null)
        {
            foreach (var (key, state) in states)
                remaining[key] = state;
        }

        var rows = new List<AchievementRow>(defs.Count + remaining.Count);
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var definition in defs)
        {
            var key = TakeExact(definition, remaining, used) ?? TakeFold(definition, defs, remaining, used);
            if (key != null)
                used.Add(key);

            var state = key != null && remaining.TryGetValue(key, out var found) ? found : null;
            rows.Add(MakeRow(key ?? definition.Name, state, defs, metadataDir, language));
        }

        foreach (var (key, state) in remaining)
        {
            if (used.Contains(key))
                continue;

            rows.Add(MakeRow(key, state, defs, metadataDir, language));
        }

        return new GameAchievementList
        {
            AppId = appId,
            GameName = string.IsNullOrEmpty(gameName) ? appId : gameName,
            Achievements = SortRows(rows)
        };
    }

    /// <summary>
    /// Obtained achievements first, newest unlock first. Everything still locked follows, by name.
    /// </summary>
    public static List<AchievementRow> SortRows(IEnumerable<AchievementRow> rows) =>
        rows.OrderByDescending(row => row.Earned)
            .ThenByDescending(row => row.Earned ? row.EarnedTime : 0)
            .ThenBy(row => row.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.ApiName, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Most recently launched or played first, then name, then appid.
    /// </summary>
    public static List<GameAchievementList> SortGames(IEnumerable<GameAchievementList> games) =>
        games.OrderByDescending(game => game.LastPlayedUtc > 0 ? game.LastPlayedUtc : game.MostRecentUnlock)
            .ThenBy(game => game.GameName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(game => game.AppId, StringComparer.Ordinal)
            .ToList();

    public static IReadOnlyList<AchievementRow> Filter(IReadOnlyList<AchievementRow> rows, AchievementVisibility visibility) =>
        visibility switch
        {
            AchievementVisibility.Obtained => rows.Where(row => row.Earned).ToList(),
            AchievementVisibility.NotObtained => rows.Where(row => !row.Earned).ToList(),
            _ => rows.ToList()
        };

    public static bool MatchesQuery(string gameName, string appId, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return true;

        var term = query.Trim();
        return gameName.Contains(term, StringComparison.OrdinalIgnoreCase)
            || appId.Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    public static string FormatSummary(int earned, int total)
    {
        var percent = total <= 0
            ? 0
            : (int)Math.Round(100.0 * earned / total, MidpointRounding.AwayFromZero);
        return $"Получено {earned} из {total} ({percent}%)";
    }

    /// <summary>
    /// The second line under an achievement: the local unlock time when it has one, and
    /// <c>current/max</c> when the file recorded a progress scale. A time of 0 is not shown — that
    /// is a missing <c>earned_time</c>, and printing 1970 would look like a real date.
    /// </summary>
    public static string FormatDetail(AchievementRow row)
    {
        var parts = new List<string>(2);
        if (row.Earned && row.EarnedTime > 0 && row.EarnedTime <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            var local = DateTimeOffset.FromUnixTimeSeconds(row.EarnedTime).LocalDateTime;
            parts.Add(local.ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        }

        if (row.HasProgress)
            parts.Add($"{row.Progress}/{row.MaxProgress}");

        return string.Join(" · ", parts);
    }

    private static string? TakeExact(
        AchievementDefinition definition,
        Dictionary<string, AchievementUnlockState> remaining,
        HashSet<string> used)
    {
        foreach (var key in remaining.Keys)
        {
            if (used.Contains(key))
                continue;

            if (string.Equals(key, definition.Name, StringComparison.OrdinalIgnoreCase))
                return key;
        }

        return null;
    }

    /// <summary>
    /// A digits-only unlock key can still belong to a zero-padded schema name. Offering the whole
    /// schema to <see cref="AchievementMetadata.FindDefinition"/> keeps its collision rule: two
    /// entries that fold onto one form match nothing, rather than this list picking whichever it
    /// happened to walk first.
    /// </summary>
    private static string? TakeFold(
        AchievementDefinition definition,
        List<AchievementDefinition> definitions,
        Dictionary<string, AchievementUnlockState> remaining,
        HashSet<string> used)
    {
        foreach (var key in remaining.Keys)
        {
            if (used.Contains(key))
                continue;

            var found = AchievementMetadata.FindDefinition(definitions, key, out var matchedExactly);
            if (matchedExactly || !ReferenceEquals(found, definition))
                continue;

            return key;
        }

        return null;
    }

    private static AchievementRow MakeRow(
        string apiName,
        AchievementUnlockState? state,
        List<AchievementDefinition> definitions,
        string metadataDir,
        string language)
    {
        var resolved = AchievementMetadata.ResolvePreferringSchema(
            state, definitions, metadataDir, apiName, language);

        return new AchievementRow
        {
            ApiName = apiName,
            DisplayName = resolved?.DisplayName ?? apiName,
            EnglishName = string.IsNullOrWhiteSpace(resolved?.EnglishName) ? apiName : resolved.EnglishName,
            Description = resolved?.Description ?? "",
            IconPath = resolved?.IconPath,
            IconGrayPath = resolved?.IconGrayPath,
            Earned = state?.Earned ?? false,
            EarnedTime = state?.Earned == true ? state.EarnedTime : 0,
            Progress = state?.Progress ?? 0,
            MaxProgress = state?.MaxProgress ?? 0,
            HasProgress = state?.HasProgress ?? false
        };
    }
}
