using System.Globalization;
using System.Text;

namespace AchievementOverlay;

/// <summary>
/// How stratege.ru turns an English name into a URL slug. Measured on every Phantom Blade Zero
/// PS5 trophy (tests/fixtures/phantom-blade-zero-slugs.json) and on the game title
/// "The Witcher 3: Wild Hunt" → <c>the_witcher_3_wild_hunt</c>.
/// </summary>
public static class StrategeSlug
{
    public static string FromDisplayName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";

        var folded = Fold(name);
        // A question mark is written out. "Will We Meet Again?" is will_we_meet_again_vopros.
        folded = folded.Replace("?", " vopros");
        // Apostrophes are dropped, not turned into a break: "The Heart's Journey" keeps the s.
        folded = folded.Replace("'", "");

        var parts = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in folded)
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch == '-')
            {
                current.Append(char.ToLowerInvariant(ch));
                continue;
            }

            if (current.Length > 0)
            {
                parts.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
            parts.Add(current.ToString());

        return string.Join('_', parts);
    }

    /// <summary>
    /// Curly apostrophes become ', and accents are removed (ö → o) so a name and its slug compare.
    /// </summary>
    public static string Fold(string name)
    {
        var straight = name
            .Replace('’', '\'')
            .Replace('‘', '\'')
            .Replace('ʼ', '\'')
            .Replace('`', '\'');
        var decomposed = straight.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                builder.Append(ch);
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
