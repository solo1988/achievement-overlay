using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AchievementOverlay;

/// <summary>
/// One row, already formatted, so the list templates only bind. The icon is decoded here and the
/// file is not held open — an emulator may still be writing the images beside it.
/// </summary>
public sealed class AchievementRowView : INotifyPropertyChanged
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
    public required string ApiName { get; init; }
    public required string EnglishName { get; init; }

    private string _tipsHeading = "";
    private string _tipsBody = "";
    private string? _tipsSourceUrl;
    private Visibility _tipsVisibility = Visibility.Collapsed;
    private Visibility _tipsSourceVisibility = Visibility.Collapsed;

    public string TipsHeading
    {
        get => _tipsHeading;
        private set => Set(ref _tipsHeading, value);
    }

    public string TipsBody
    {
        get => _tipsBody;
        private set => Set(ref _tipsBody, value);
    }

    public string? TipsSourceUrl
    {
        get => _tipsSourceUrl;
        private set => Set(ref _tipsSourceUrl, value);
    }

    public Visibility TipsVisibility
    {
        get => _tipsVisibility;
        private set => Set(ref _tipsVisibility, value);
    }

    public Visibility TipsSourceVisibility
    {
        get => _tipsSourceVisibility;
        private set => Set(ref _tipsSourceVisibility, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void ShowTipsLoading()
    {
        TipsHeading = "Как получить…";
        TipsBody = "Загрузка подсказок…";
        TipsSourceUrl = null;
        TipsSourceVisibility = Visibility.Collapsed;
        TipsVisibility = Visibility.Visible;
    }

    public void ApplyTips(StrategeAchievementTips tips)
    {
        TipsSourceUrl = tips.SourceUrl;
        TipsSourceVisibility = string.IsNullOrEmpty(tips.SourceUrl) ? Visibility.Collapsed : Visibility.Visible;
        if (!tips.Found || tips.Tips.Count == 0)
        {
            TipsHeading = "Как получить (0)";
            TipsBody = "Подсказки не найдены";
            TipsVisibility = Visibility.Visible;
            return;
        }

        TipsHeading = $"Как получить ({tips.Tips.Count})";
        TipsBody = string.Join("\n\n", tips.Tips.Select(FormatTip));
        TipsVisibility = Visibility.Visible;
    }

    private static string FormatTip(StrategeTip tip)
    {
        var who = string.IsNullOrEmpty(tip.Author) ? "Автор неизвестен" : tip.Author;
        var when = string.IsNullOrEmpty(tip.Date) ? "" : $" — {tip.Date}";
        return $"{who}{when} · {tip.Hearts}\n{tip.Text}";
    }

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
                string.IsNullOrWhiteSpace(row.EnglishName) ? row.ApiName : row.EnglishName),
            ApiName = row.ApiName,
            EnglishName = string.IsNullOrWhiteSpace(row.EnglishName) ? row.ApiName : row.EnglishName
        };
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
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
