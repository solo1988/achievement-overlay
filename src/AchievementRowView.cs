using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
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
    public string? ScreenshotPath { get; init; }
    public ImageSource? Screenshot { get; private set; }
    public Visibility ScreenshotVisibility { get; private set; } = Visibility.Collapsed;
    public Visibility CameraVisibility { get; init; } = Visibility.Collapsed;

    private string _tipsHeading = "";
    private string? _tipsSourceUrl;
    private Visibility _tipsVisibility = Visibility.Collapsed;
    private Visibility _tipsSourceVisibility = Visibility.Collapsed;

    public string TipsHeading
    {
        get => _tipsHeading;
        private set => Set(ref _tipsHeading, value);
    }

    public ObservableCollection<TipLineView> TipItems { get; } = new();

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
        TipItems.Clear();
        TipItems.Add(new TipLineView { Author = "Загрузка подсказок…", Meta = "" });
        TipsSourceUrl = null;
        TipsSourceVisibility = Visibility.Collapsed;
        TipsVisibility = Visibility.Visible;
    }

    public void ApplyTips(StrategeAchievementTips tips)
    {
        TipsSourceUrl = tips.SourceUrl;
        TipsSourceVisibility = string.IsNullOrEmpty(tips.SourceUrl) ? Visibility.Collapsed : Visibility.Visible;
        TipItems.Clear();
        var count = CountTips(tips.Tips);
        if (!tips.Found || count == 0)
        {
            TipsHeading = "Как получить (0)";
            TipItems.Add(new TipLineView { Author = "Подсказки не найдены", Meta = "" });
            TipsVisibility = Visibility.Visible;
            return;
        }

        TipsHeading = $"Как получить ({count})";
        foreach (var tip in tips.Tips)
            AddTip(tip);
        TipsVisibility = Visibility.Visible;
    }

    private void AddTip(StrategeTip tip)
    {
        var line = TipLineView.From(tip);
        TipItems.Add(line);
        _ = line.LoadImagesAsync();
        foreach (var reply in tip.Replies)
            AddTip(reply);
    }

    private static int CountTips(IReadOnlyList<StrategeTip> tips)
        => tips.Sum(tip => 1 + CountTips(tip.Replies));

    public static AchievementRowView From(
        AchievementRow row,
        string gameName,
        string appId,
        string? screenshotRoot = null,
        IEnumerable<string>? linkTemplates = null,
        IReadOnlyDictionary<string, string>? linkOverrides = null)
    {
        var detail = AchievementCatalog.FormatDetail(row);
        var name = string.IsNullOrEmpty(row.DisplayName) ? row.ApiName : row.DisplayName;
        var initial = name.Length == 0 ? "?" : name[..1].ToUpperInvariant();
        var iconPath = ChooseIconPath(row);
        // A real gray file is already the locked picture, so it is drawn at full strength. Dimming
        // is only the stand-in for a schema that never shipped a gray icon.
        var hasGray = !row.Earned && !string.IsNullOrEmpty(row.IconGrayPath);
        var shot = row.Earned && !string.IsNullOrEmpty(screenshotRoot)
            ? UnlockScreenshot.FindNewest(screenshotRoot, appId, name, row.EnglishName, row.ApiName)
            : null;

        var view = new AchievementRowView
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
                string.IsNullOrWhiteSpace(row.EnglishName) ? row.ApiName : row.EnglishName,
                linkTemplates,
                linkOverrides,
                appId),
            ApiName = row.ApiName,
            EnglishName = string.IsNullOrWhiteSpace(row.EnglishName) ? row.ApiName : row.EnglishName,
            ScreenshotPath = shot,
            CameraVisibility = shot == null ? Visibility.Collapsed : Visibility.Visible
        };
        if (shot != null)
            view.LoadScreenshot(shot);
        return view;
    }

    private void LoadScreenshot(string path)
    {
        var context = SynchronizationContext.Current;
        _ = Task.Run(() =>
        {
            var image = TipLineView.LoadFrozen(path, 960);
            if (image == null)
                return;
            if (context == null)
                ApplyScreenshot(image);
            else
                context.Post(_ => ApplyScreenshot(image), null);
        });
    }

    private void ApplyScreenshot(ImageSource image)
    {
        Screenshot = image;
        ScreenshotVisibility = Visibility.Visible;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Screenshot)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScreenshotVisibility)));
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

    public static ImageSource? LoadIcon(string? path)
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

/// <summary>One tip or reply, already free of HTML, for the list expander.</summary>
public sealed class TipLineView : INotifyPropertyChanged
{
    public string Author { get; init; } = "";
    public string Meta { get; init; } = "";
    public Thickness Indent { get; init; }
    public IReadOnlyList<TipFragmentView> Fragments { get; init; } = Array.Empty<TipFragmentView>();

    private ImageSource? _avatar;
    public ImageSource? Avatar
    {
        get => _avatar;
        private set
        {
            _avatar = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Avatar)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AvatarVisibility)));
        }
    }

    public Visibility AvatarVisibility => Avatar == null ? Visibility.Collapsed : Visibility.Visible;

    public event PropertyChangedEventHandler? PropertyChanged;

    public static TipLineView From(StrategeTip tip)
    {
        var meta = string.IsNullOrEmpty(tip.Date) ? $" · {tip.Hearts}" : $" — {tip.Date} · {tip.Hearts}";
        return new TipLineView
        {
            Author = string.IsNullOrEmpty(tip.Author) ? "Автор неизвестен" : tip.Author,
            Meta = meta,
            Indent = new Thickness(Math.Max(0, tip.Level - 1) * 24, 6, 0, 0),
            Fragments = tip.Parts.Select(TipFragmentView.From).ToList(),
            _avatarUrl = tip.AvatarUrl
        };
    }

    private string? _avatarUrl;

    public async Task LoadImagesAsync()
    {
        if (!string.IsNullOrEmpty(_avatarUrl))
        {
            var path = await StrategeImageCache.EnsureAsync(_avatarUrl).ConfigureAwait(true);
            var image = LoadFrozen(path, 64);
            if (image != null)
                Avatar = image;
        }

        foreach (var fragment in Fragments)
            await fragment.LoadImageAsync().ConfigureAwait(true);
    }

    internal static ImageSource? LoadFrozen(string? path, int decodeWidth)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return null;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = decodeWidth;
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

public sealed class TipFragmentView : INotifyPropertyChanged
{
    public string Kind { get; init; } = "text";
    public string Text { get; init; } = "";
    public string? Url { get; init; }
    public string? LocalPath { get; set; }

    /// <summary>The file on disk when collection stored one, otherwise the remote address.</summary>
    public string? OpenUrl => !string.IsNullOrEmpty(LocalPath) && File.Exists(LocalPath) ? LocalPath : Url;

    private ImageSource? _image;
    public ImageSource? Image
    {
        get => _image;
        private set
        {
            _image = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ImageVisibility)));
        }
    }

    public Visibility TextVisibility => Kind == "text" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LinkVisibility => Kind == "link" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ImageVisibility => Kind == "image" && Image != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SpoilerVisibility => Kind == "spoiler" ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public static TipFragmentView From(StrategePart part) => new()
    {
        Kind = part.Kind,
        Text = part.Text,
        Url = part.Url,
        LocalPath = part.LocalPath
    };

    public async Task LoadImageAsync()
    {
        if (Kind != "image" || string.IsNullOrEmpty(Url))
            return;

        var path = !string.IsNullOrEmpty(LocalPath) && File.Exists(LocalPath)
            ? LocalPath
            : await StrategeImageCache.EnsureAsync(Url).ConfigureAwait(true);
        if (!string.IsNullOrEmpty(path))
        {
            LocalPath = path;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OpenUrl)));
        }

        var image = TipLineView.LoadFrozen(path, 720);
        if (image != null)
            Image = image;
    }
}
