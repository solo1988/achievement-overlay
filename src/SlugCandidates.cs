namespace AchievementOverlay;

/// <summary>
/// Several sites shorten a title differently. Candidates are tried in order until one page exists.
/// </summary>
public static class SlugCandidates
{
    private static readonly string[] EditionSuffixes =
    [
        "game of the year",
        "goty",
        "definitive edition",
        "complete edition",
        "anniversary edition",
        "director's cut",
        "directors cut",
        "remastered"
    ];

    public static IReadOnlyList<string> Hyphenated(string? name) => Build(name, hyphen: true);

    public static IReadOnlyList<string> Underscored(string? name) => Build(name, hyphen: false);

    private static IReadOnlyList<string> Build(string? name, bool hyphen)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(name))
            return list;

        foreach (var variant in Names(name))
        {
            var slug = StrategeSlug.FromDisplayName(variant);
            if (hyphen)
                slug = slug.Replace('_', '-');
            if (slug.Length == 0 || list.Contains(slug, StringComparer.OrdinalIgnoreCase))
                continue;
            list.Add(slug);
        }

        return list;
    }

    private static IEnumerable<string> Names(string name)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stage = new List<string>();

        void Add(string? value)
        {
            var text = value?.Trim();
            if (string.IsNullOrEmpty(text) || !seen.Add(text))
                return;
            stage.Add(text);
        }

        Add(name);
        Add(CutSubtitle(name));

        foreach (var current in stage.ToList())
            Add(StripEdition(current));

        foreach (var current in stage.ToList())
            Add(StripThe(current));

        return stage;
    }

    private static string? CutSubtitle(string name)
    {
        var earliest = -1;
        var length = 0;
        foreach (var separator in new[] { ":", " — ", " – ", " - " })
        {
            var index = name.IndexOf(separator, StringComparison.Ordinal);
            if (index > 0 && (earliest < 0 || index < earliest))
            {
                earliest = index;
                length = separator.Length;
            }
        }

        if (earliest <= 0)
            return null;
        _ = length;
        return name[..earliest];
    }

    private static string? StripEdition(string name)
    {
        var current = StrategeSlug.Fold(name).Trim();
        var changed = false;
        var again = true;
        while (again)
        {
            again = false;
            foreach (var suffix in EditionSuffixes)
            {
                if (!current.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    continue;
                current = current[..^suffix.Length].Trim().TrimEnd(':', '-', '–', '—').Trim();
                changed = true;
                again = current.Length > 0;
                break;
            }
        }

        return changed && current.Length > 0 ? current : null;
    }

    private static string? StripThe(string name)
    {
        var folded = StrategeSlug.Fold(name).Trim();
        return folded.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? folded[4..].Trim() : null;
    }
}
