using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AchievementOverlay;

/// <summary>
/// One row, already formatted, so the list templates only bind. The icon is decoded here and the
/// file is not held open — an emulator may still be writing the images beside it.
/// </summary>
public sealed class AchievementRowView
{
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required string Status { get; init; }
    public required string Detail { get; init; }
    public required string Initial { get; init; }
    public required bool Earned { get; init; }
    public required double IconOpacity { get; init; }
    public ImageSource? Icon { get; init; }
    public Visibility DescriptionVisibility { get; init; }
    public Visibility DetailVisibility { get; init; }
    public required string YouTubeUrl { get; init; }

    public static AchievementRowView From(AchievementRow row, string gameName, string appId)
    {
        var detail = AchievementCatalog.FormatDetail(row);
        var name = string.IsNullOrEmpty(row.DisplayName) ? row.ApiName : row.DisplayName;
        var initial = name.Length == 0 ? "?" : name[..1].ToUpperInvariant();
        var iconPath = ChooseIconPath(row);
        // A real gray file is already the locked picture, so it is drawn at full strength. Dimming
        // is only the stand-in for a schema that never shipped a gray icon.
        var hasGray = !row.Earned && !string.IsNullOrEmpty(row.IconGrayPath);

        return new AchievementRowView
        {
            DisplayName = name,
            Description = row.Description,
            DescriptionVisibility = string.IsNullOrEmpty(row.Description) ? Visibility.Collapsed : Visibility.Visible,
            Status = row.Earned ? "Получено" : "Не получено",
            Detail = detail,
            DetailVisibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible,
            Initial = initial,
            Earned = row.Earned,
            IconOpacity = row.Earned || hasGray ? 1 : 0.45,
            Icon = LoadIcon(iconPath),
            // The search is always the English name. The name drawn on the row follows the
            // configured language, and a Russian title searches for the wrong videos.
            YouTubeUrl = AchievementLinks.YouTube(
                string.IsNullOrWhiteSpace(gameName) ? appId : gameName,
                string.IsNullOrWhiteSpace(row.EnglishName) ? row.ApiName : row.EnglishName)
        };
    }

    /// <summary>The color icon once it is earned, the gray one while it is not.</summary>
    public static string? ChooseIconPath(AchievementRow row)
        => row.Earned ? row.IconPath : row.IconGrayPath ?? row.IconPath;

    private static ImageSource? LoadIcon(string? path)
    {
        if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || !File.Exists(path))
            return null;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 96;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }
}
