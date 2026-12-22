using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace AchievementOverlay;

public partial class OverlayPanelWindow
{
    private LibraryShelf DefaultShelf()
    {
        var current = ShelfGames(LibraryShelf.Current).Count;
        var archive = ShelfGames(LibraryShelf.Archive).Count;
        return current == 0 && archive > 0 ? LibraryShelf.Archive : LibraryShelf.Current;
    }

    private List<GameAchievementList> ShelfGames(LibraryShelf shelf)
    {
        return _games.Where(game =>
        {
            var hasExe = _launcher?.HasExe(game.AppId, game.GameName) == true;
            return shelf == LibraryShelf.Current ? hasExe : !hasExe;
        }).ToList();
    }

    private Border ShelfTab(string text, LibraryShelf shelf)
    {
        var selected = _nav.Shelf == shelf;
        var tab = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(0, 2, 0, 2),
            Margin = new Thickness(0, 0, 30, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 20,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = selected
                    ? Brushes.White
                    : new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF))
            }
        };
        tab.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            if (_nav.Shelf == shelf)
                return;
            _hoverSelectGeneration++;
            _nav = _nav with
            {
                Shelf = shelf,
                Index = 0,
                Focus = LibraryFocus.Games,
                Action = LibraryAction.Play
            };
            Render();
        };
        return tab;
    }

    private void OpenLibraryGame(GameAchievementList game, PanelSection section = PanelSection.Overview)
    {
        _libraryIndex = _nav.Index;
        _game = game;
        _fromLibrary = true;
        _nav = new PanelNav(false, PanelTab.Achievements, 0, 0, _openingFilter, Section: section, Shelf: _nav.Shelf);
        _overview = null;
        _overviewAppId = null;
        _overviewFailedAppId = null;
        _mediaIndex = 0;
    }

    private void OpenLibrarySection(LibraryAction action)
    {
        if (action == LibraryAction.Play)
        {
            LaunchLibraryGame();
            return;
        }

        if (_nav.Index < 0 || _nav.Index >= _cards.Count)
            return;
        var game = _cards[_nav.Index].Game;
        if (game == null)
            return;
        OpenLibraryGame(
            game,
            action == LibraryAction.Useful ? PanelSection.Useful : PanelSection.Achievements);
    }

    private void BindLibraryPointer(FrameworkElement tile, int index, string appId)
    {
        tile.Cursor = System.Windows.Input.Cursors.Hand;
        tile.MouseEnter += (_, _) =>
        {
            try
            {
                HighlightLibraryTile(tile, selected: index == _nav.Index, hover: true);
                ScheduleLibraryHover(index, appId);
            }
            catch (Exception ex)
            {
                Logger.Error($"Library hover: {ex}");
            }
        };
        tile.MouseLeave += (_, _) =>
        {
            try
            {
                _hoverSelectGeneration++;
                HighlightLibraryTile(tile, selected: index == _nav.Index, hover: false);
            }
            catch (Exception ex)
            {
                Logger.Error($"Library hover: {ex}");
            }
        };
        tile.MouseLeftButtonUp += (_, args) =>
        {
            try
            {
                args.Handled = true;
                _hoverSelectGeneration++;
                _nav = _nav with { Index = index, Focus = LibraryFocus.Games };
                ActivateCard();
                Render();
            }
            catch (Exception ex)
            {
                Logger.Error($"Library click: {ex}");
            }
        };
    }

    private void ScheduleLibraryHover(int index, string appId)
    {
        if (_nav.Focus != LibraryFocus.Games || index == _nav.Index || _powerDialogOpen)
            return;
        var generation = ++_hoverSelectGeneration;
        _ = SelectLibraryHoverAsync(index, appId, generation);
    }

    private async Task SelectLibraryHoverAsync(int index, string appId, int generation)
    {
        try
        {
            await Task.Delay(160).ConfigureAwait(false);
            if (generation != _hoverSelectGeneration || !IsLoaded || !IsVisible)
                return;
            await Dispatcher.InvokeAsync(() =>
            {
                if (generation != _hoverSelectGeneration || !_nav.Library
                    || _nav.Focus != LibraryFocus.Games || _powerDialogOpen)
                    return;
                if (index < 0 || index >= _cards.Count || _cards[index].Game?.AppId != appId)
                    return;
                if (_nav.Index == index)
                    return;
                _nav = _nav with { Index = index };
                Render();
            });
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Library hover {appId}: {ex.Message}");
        }
    }

    private static void HighlightLibraryTile(FrameworkElement tile, bool selected, bool hover)
    {
        if (tile is not Border border)
            return;
        border.Opacity = selected ? 1.0 : hover ? 0.95 : 0.84;
        if (border.RenderTransform is ScaleTransform scale)
        {
            var value = selected ? 1.05 : hover ? 1.02 : 1.0;
            scale.ScaleX = value;
            scale.ScaleY = value;
        }
    }

    private UIElement OverviewPane()
    {
        try
        {
            return OverviewPaneCore();
        }
        catch (Exception ex)
        {
            Logger.Error($"Overview: {ex}");
            return Label(UiText.T("Could not load Steam store details"), 16, true);
        }
    }

    internal UIElement OverviewPaneCore()
    {
        var game = CurrentGame();
        var root = new StackPanel();
        if (game == null)
            return root;

        root.Children.Add(OverviewCover(game));

        var exe = _launcher?.ResolveExe(game.AppId, game.GameName);
        var actions = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var playLabel = _keyboard ? UiText.T("Play") : "[X] " + UiText.T("Play");
        var play = OverviewAction(playLabel, !string.IsNullOrEmpty(exe), primary: true);
        play.Click += (_, _) => LaunchCurrentGame();
        actions.Children.Add(play);

        var choose = OverviewAction(_launcher?.HasManualExe(game.AppId) == true ? UiText.T("Change .exe") : UiText.T("Choose .exe"), true);
        choose.Click += (_, _) => ChooseExecutable(game);
        actions.Children.Add(choose);

        if (_launcher?.HasManualExe(game.AppId) == true)
        {
            var reset = OverviewAction(UiText.T("Reset .exe"), true);
            reset.Click += (_, _) =>
            {
                _launcher.ClearManualExe(game.AppId);
                Render();
            };
            actions.Children.Add(reset);
        }

        root.Children.Add(actions);
        root.Children.Add(Label(
            string.IsNullOrEmpty(exe) ? UiText.T("No executable") : Path.GetFileName(exe),
            13, false));
        root.Children.Add(Label(game.Summary, 14, true));
        var playtime = HeaderMeta(game);
        if (!string.IsNullOrWhiteSpace(playtime))
            root.Children.Add(Label(playtime, 13, false));
        return root;
    }

    private UIElement OverviewDetail()
    {
        try
        {
            return OverviewDetailCore();
        }
        catch (Exception ex)
        {
            Logger.Error($"Overview detail: {ex}");
            return Label(UiText.T("Could not load Steam store details"), 16, true);
        }
    }

    internal UIElement OverviewDetailCore()
    {
        var game = CurrentGame();
        var root = new StackPanel();
        if (game == null)
            return root;

        var details = CurrentOverviewDetails(game);
        if (details == null)
        {
            if (_overviewFailedAppId == game.AppId)
            {
                root.Children.Add(Label(UiText.T("Could not load Steam store details"), 15, true));
                var retry = ActionButton(UiText.T("Retry"), true);
                retry.Click += (_, _) =>
                {
                    _overviewFailedAppId = null;
                    _ = LoadOverviewAsync(game.AppId);
                    Render();
                };
                root.Children.Add(retry);
            }
            else
            {
                root.Children.Add(Label(UiText.T("Loading from Steam…"), 15, false));
                if (_overviewLoadingAppId != game.AppId)
                    _ = LoadOverviewAsync(game.AppId);
            }

            return root;
        }

        var meta = new List<string>();
        if (details.Developers.Count > 0)
            meta.Add(string.Join(", ", details.Developers));
        if (details.Publishers.Count > 0)
            meta.Add(string.Join(", ", details.Publishers));
        if (!string.IsNullOrWhiteSpace(details.ReleaseDate))
            meta.Add(details.ReleaseDate);
        if (details.Genres.Count > 0)
            meta.Add(string.Join(", ", details.Genres));
        if (meta.Count > 0)
            root.Children.Add(Label(string.Join("   ", meta), 14, false));

        if (!string.IsNullOrWhiteSpace(details.ShortDescription))
            root.Children.Add(Label(details.ShortDescription, 16, true));
        if (!string.IsNullOrWhiteSpace(details.About))
            root.Children.Add(Label(details.About, 14, false));

        try
        {
            root.Children.Add(MediaViewer(game, details));
        }
        catch (Exception ex)
        {
            Logger.Error($"Overview media viewer: {ex}");
        }

        return root;
    }

    private SteamStoreDetails? CurrentOverviewDetails(GameAchievementList game)
    {
        var details = _overviewAppId == game.AppId ? _overview : _store.Existing(game.AppId);
        if (details == null)
            return null;
        _overview = details;
        _overviewAppId = game.AppId;
        _overviewFailedAppId = null;
        return details;
    }

    private static System.Windows.Controls.Button OverviewAction(string text, bool enabled, bool primary = false)
    {
        var button = ActionButton(text, enabled, primary);
        button.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
        button.Margin = new Thickness(0, 0, 0, 8);
        return button;
    }

    private FrameworkElement OverviewCover(GameAchievementList game)
    {
        var frame = new Border
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            Height = 108,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x10, 0x12, 0x18)),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 0, 12)
        };
        frame.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width > 0)
                frame.Height = Math.Max(72, e.NewSize.Width * 215.0 / 460.0);
        };
        var image = new Image { Stretch = Stretch.UniformToFill };
        frame.Child = image;
        var cached = _backgrounds.ExistingHeader(game.AppId);
        if (cached != null)
            image.Source = LoadArt(cached);
        else
            _ = LoadOverviewCoverAsync(game.AppId, image);
        RoundClip(frame, 12);
        return frame;
    }

    private async Task LoadOverviewCoverAsync(string appId, Image image)
    {
        try
        {
            var path = await _backgrounds.EnsureHeaderAsync(appId, enabled: true).ConfigureAwait(false);
            if (path == null)
                return;
            await Dispatcher.InvokeAsync(() => image.Source = LoadArt(path));
        }
        catch (Exception ex)
        {
            Logger.Error($"Overview cover {appId}: {ex}");
        }
    }

    internal UIElement MediaViewer(GameAchievementList game, SteamStoreDetails? details)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 12) };
        var items = MediaItems(details);
        if (items.Count == 0)
            return panel;

        _mediaIndex = Math.Clamp(_mediaIndex, 0, items.Count - 1);
        var current = items[_mediaIndex];
        var stage = new Grid { Height = 280, Margin = new Thickness(0, 0, 0, 8) };
        var image = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        stage.Children.Add(image);
        _ = LoadPreviewImageAsync(game.AppId, current, image);
        if (details != null)
            _ = _store.PrefetchScreenshotsAsync(game.AppId, details.Screenshots, ScreenshotIndex(items, _mediaIndex));

        stage.Cursor = System.Windows.Input.Cursors.Hand;
        stage.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            OpenSelectedMedia();
        };
        if (current.Movie != null)
        {
            var play = new System.Windows.Controls.Button
            {
                Content = "▶",
                FontSize = 36,
                Width = 84,
                Height = 84,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            play.Click += (_, _) => PlayTrailer(current.Movie);
            stage.Children.Add(play);
        }

        var nav = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var prev = ActionButton("‹", items.Count > 1);
        prev.Click += (_, _) => StepMedia(-1);
        var next = ActionButton("›", items.Count > 1);
        next.Click += (_, _) => StepMedia(1);
        DockPanel.SetDock(prev, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        nav.Children.Add(prev);
        nav.Children.Add(next);
        nav.Children.Add(Label(current.Title, 14, true));

        var strip = new WrapPanel();
        for (var i = 0; i < items.Count; i++)
        {
            var index = i;
            var thumb = new Border
            {
                Width = 120,
                Height = 68,
                Margin = new Thickness(0, 0, 8, 8),
                BorderThickness = new Thickness(i == _mediaIndex ? 2 : 1),
                BorderBrush = new SolidColorBrush(i == _mediaIndex ? Colors.White : Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x10, 0x12, 0x18)),
                Cursor = System.Windows.Input.Cursors.Hand,
                ClipToBounds = true
            };
            var thumbImage = new Image { Stretch = Stretch.UniformToFill };
            _ = LoadMediaImageAsync(game.AppId, items[i].PreviewUrl, items[i].ThumbFile, thumbImage, SteamStoreDetailsCache.ThumbDecodeWidth);
            if (items[i].Movie != null)
            {
                // The image can belong to only one parent. Put it in the badge grid
                // before that grid becomes the thumbnail's child.
                var badge = new Grid();
                badge.Children.Add(thumbImage);
                badge.Children.Add(new TextBlock
                {
                    Text = "▶",
                    FontSize = 18,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = Brushes.White
                });
                thumb.Child = badge;
            }
            else
            {
                thumb.Child = thumbImage;
            }

            thumb.MouseLeftButtonUp += (_, args) =>
            {
                args.Handled = true;
                _mediaIndex = index;
                if (items[index].Movie == null)
                    OpenSelectedMedia();
                else
                    Render();
            };
            strip.Children.Add(thumb);
        }

        panel.Children.Add(stage);
        panel.Children.Add(nav);
        panel.Children.Add(strip);
        return panel;
    }

    private void StepMedia(int delta)
    {
        var count = MediaItems(_overview).Count;
        if (count == 0)
            return;
        _mediaIndex = (_mediaIndex + delta + count) % count;
        Render();
    }

    private void PlayTrailer(SteamMovie movie)
    {
        var url = SteamCdn.PreferFastly(movie.Hls);
        if (string.IsNullOrWhiteSpace(url))
            url = movie.Hls;
        if (string.IsNullOrWhiteSpace(url))
            return;
        CloseTrailer();
        var player = new SteamVideoPlayerWindow(movie.Name, url) { Owner = this };
        _trailer = player;
        player.Closed += (_, _) =>
        {
            if (ReferenceEquals(_trailer, player))
                _trailer = null;
        };
        player.Show();
    }

    private void ChooseExecutable(GameAchievementList game)
    {
        var previous = Topmost;
        Topmost = false;
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Launchable (*.exe;*.bat;*.cmd)|*.exe;*.bat;*.cmd",
                CheckFileExists = true
            };
            if (dialog.ShowDialog() == true && _launcher != null)
            {
                _launcher.SetManualExe(game.AppId, dialog.FileName);
                Render();
            }
        }
        finally
        {
            Topmost = previous;
            Activate();
        }
    }

    private async Task LoadOverviewAsync(string appId)
    {
        _overviewLoadingAppId = appId;
        try
        {
            var details = await _store.EnsureAsync(appId).ConfigureAwait(false);
            await Dispatcher.InvokeAsync(() =>
            {
                if (_overviewLoadingAppId == appId)
                    _overviewLoadingAppId = null;
                if (_game?.AppId != appId || _nav.Section != PanelSection.Overview)
                    return;
                _overview = details;
                _overviewAppId = details == null ? null : appId;
                _overviewFailedAppId = details == null ? appId : null;
                Render();
            });
        }
        catch (Exception ex)
        {
            Logger.Error($"Overview {appId}: {ex}");
            await Dispatcher.InvokeAsync(() =>
            {
                if (_overviewLoadingAppId == appId)
                    _overviewLoadingAppId = null;
                if (_game?.AppId == appId && _nav.Section == PanelSection.Overview)
                {
                    _overviewFailedAppId = appId;
                    Render();
                }
            });
        }
    }

    private async Task LoadPreviewImageAsync(string appId, MediaItem item, Image image)
    {
        try
        {
            await ShowCachedOrDownloadAsync(appId, item.PreviewUrl, item.ThumbFile, image, SteamStoreDetailsCache.PreviewDecodeWidth)
                .ConfigureAwait(false);
            if (item.Movie != null || string.IsNullOrWhiteSpace(item.FullUrl))
                return;
            await ShowCachedOrDownloadAsync(appId, item.FullUrl, item.FullFile, image, SteamStoreDetailsCache.PreviewDecodeWidth)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Error($"Overview media {appId}: {ex}");
        }
    }

    private async Task LoadMediaImageAsync(string appId, string url, string fileName, Image image, int decodeWidth)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;
        try
        {
            await ShowCachedOrDownloadAsync(appId, url, fileName, image, decodeWidth).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Error($"Overview media {appId}: {ex}");
        }
    }

    private async Task ShowCachedOrDownloadAsync(string appId, string url, string fileName, Image image, int decodeWidth)
    {
        var cached = _store.ExistingMedia(appId, fileName);
        if (cached != null)
            await AssignMediaAsync(image, cached, decodeWidth).ConfigureAwait(false);

        var path = await _store.EnsureMediaAsync(appId, url, fileName).ConfigureAwait(false);
        if (path == null || string.Equals(path, cached, StringComparison.OrdinalIgnoreCase))
            return;
        await AssignMediaAsync(image, path, decodeWidth).ConfigureAwait(false);
    }

    private async Task AssignMediaAsync(Image image, string path, int decodeWidth)
    {
        var source = await Task.Run(() => DecodeMedia(path, decodeWidth)).ConfigureAwait(false);
        if (source == null)
            return;
        await Dispatcher.InvokeAsync(() => image.Source = source);
    }

    internal static BitmapImage? DecodeMedia(string path, int decodeWidth)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (decodeWidth > 0)
                image.DecodePixelWidth = decodeWidth;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or FileFormatException)
        {
            Logger.Warn($"Overview media decode '{path}': {ex.Message}");
            return null;
        }
    }

    private static System.Windows.Controls.Button ActionButton(string text, bool enabled, bool primary = false)
    {
        var play = primary;
        var button = new System.Windows.Controls.Button
        {
            Content = text,
            Margin = new Thickness(0, 0, 10, 8),
            Padding = play ? new Thickness(28, 11, 28, 11) : new Thickness(20, 11, 20, 11),
            FontSize = play ? 15 : 14,
            FontWeight = play ? FontWeights.SemiBold : FontWeights.Normal,
            IsEnabled = enabled,
            Cursor = enabled ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow,
            Foreground = play ? new SolidColorBrush(Color.FromRgb(0x11, 0x13, 0x18)) : Brushes.White,
            Background = play
                ? new SolidColorBrush(Color.FromArgb(enabled ? (byte)0xF2 : (byte)0x66, 0xFF, 0xFF, 0xFF))
                : new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
            BorderBrush = play ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(play ? 0 : 1)
        };
        button.Template = PillTemplate();
        button.MouseEnter += (_, _) =>
        {
            if (!button.IsEnabled)
                return;
            button.Background = play
                ? Brushes.White
                : new SolidColorBrush(Color.FromArgb(0x3B, 0xFF, 0xFF, 0xFF));
        };
        button.MouseLeave += (_, _) =>
        {
            button.Background = play
                ? new SolidColorBrush(Color.FromArgb(button.IsEnabled ? (byte)0xF2 : (byte)0x66, 0xFF, 0xFF, 0xFF))
                : new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        };
        return button;
    }

    private static ControlTemplate PillTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(22));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        return new ControlTemplate(typeof(System.Windows.Controls.Button)) { VisualTree = border };
    }

    private static List<MediaItem> MediaItems(SteamStoreDetails? details)
    {
        var items = new List<MediaItem>();
        if (details == null)
            return items;
        foreach (var movie in details.Movies)
        {
            items.Add(new MediaItem(
                string.IsNullOrWhiteSpace(movie.Name) ? "Trailer" : movie.Name,
                movie.Thumbnail,
                "",
                SteamStoreDetailsCache.MovieThumbName(movie.Id),
                "",
                movie));
        }

        var shot = 0;
        foreach (var screenshot in details.Screenshots)
        {
            shot++;
            var thumb = string.IsNullOrWhiteSpace(screenshot.Thumbnail) ? screenshot.Full : screenshot.Thumbnail;
            var full = string.IsNullOrWhiteSpace(screenshot.Full) ? screenshot.Thumbnail : screenshot.Full;
            items.Add(new MediaItem(
                "Screenshot " + shot,
                thumb,
                full,
                SteamStoreDetailsCache.ShotThumbName(shot),
                SteamStoreDetailsCache.ShotFullName(shot),
                null));
        }

        return items;
    }

    private static int ScreenshotIndex(IReadOnlyList<MediaItem> items, int mediaIndex)
    {
        var shots = 0;
        for (var i = 0; i <= mediaIndex && i < items.Count; i++)
        {
            if (items[i].Movie != null)
                continue;
            if (i == mediaIndex)
                return shots;
            shots++;
        }

        return Math.Max(0, shots - 1);
    }

    private readonly record struct MediaItem(
        string Title,
        string PreviewUrl,
        string FullUrl,
        string ThumbFile,
        string FullFile,
        SteamMovie? Movie);
}
