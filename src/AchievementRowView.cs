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

    public static AchievementRowView From(AchievementRow row)
    {
        var detail = AchievementCatalog.FormatDetail(row);
        var name = string.IsNullOrEmpty(row.DisplayName) ? row.ApiName : row.DisplayName;
        var initial = name.Length == 0 ? "?" : name[..1].ToUpperInvariant();

        return new AchievementRowView
        {
            DisplayName = name,
            Description = row.Description,
            DescriptionVisibility = string.IsNullOrEmpty(row.Description) ? Visibility.Collapsed : Visibility.Visible,
            Status = row.Earned ? "Obtained" : "Not obtained",
            Detail = detail,
            DetailVisibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible,
            Initial = initial,
            Earned = row.Earned,
            IconOpacity = row.Earned ? 1 : 0.45,
            Icon = LoadIcon(row.IconPath)
        };
    }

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
