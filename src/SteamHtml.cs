using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AchievementOverlay;

/// <summary>Turns Steam store HTML into readable paragraphs.</summary>
public static class SteamHtml
{
    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return "";

        var text = html.Replace("\r\n", "\n");
        text = Regex.Replace(text, @"<(br|BR)\s*/?>", "\n");
        text = Regex.Replace(text, @"</(p|div|h[1-6]|li|tr)>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<li[^>]*>", "• ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<[^>]+>", "");
        text = WebUtility.HtmlDecode(text);
        var lines = text.Split('\n')
            .Select(line => Regex.Replace(line, @"[ \t]+", " ").Trim())
            .ToList();

        var builder = new StringBuilder();
        var blank = false;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                if (!blank && builder.Length > 0)
                    builder.AppendLine();
                blank = true;
                continue;
            }

            builder.AppendLine(line);
            blank = false;
        }

        return builder.ToString().Trim();
    }
}
