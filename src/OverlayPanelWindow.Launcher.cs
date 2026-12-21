using System.IO;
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

    private Border ShelfPill(string text, LibraryShelf shelf)
    {
        var pill = Pill(text, _nav.Shelf == shelf);
        pill.Cursor = System.Windows.Input.Cursors.Hand;
        pill.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            if (_nav.Shelf == shelf)
                return;
            _nav = _nav with { Shelf = shelf, Index = 0 };
            Render();
        };
        return pill;
    }

    private void OpenLibraryGame(GameAchievementList game)
    {
        _libraryIndex = _nav.Index;
        _game = game;
        _fromLibrary = true;
        _nav = new PanelNav(false, PanelTab.Achievements, 0, 0, _openingFilter, Section: PanelSection.Overview, Shelf: _nav.Shelf);
        _overview = null;
        _overviewAppId = null;
        _mediaIndex = 0;
    }

    private void BindLibraryPointer(FrameworkElement tile, int index, string appId)
    {
        tile.Cursor = System.Windows.Input.Cursors.Hand;
        tile.MouseEnter += (_, _) =>
        {
            _hoverAppId = appId;
            HighlightLibraryTile(tile, selected: index == _nav.Index, hover: true);
            RefreshGameArt();
        };
        tile.MouseLeave += (_, _) =>
        {
            if (_hoverAppId == appId)
                _hoverAppId = null;
            HighlightLibraryTile(tile, selected: index == _nav.Index, hover: false);
            RefreshGameArt();
        };
        tile.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            _nav = _nav with { Index = index };
            ActivateCard();
            Render();
        };
    }

    private static void HighlightLibraryTile(FrameworkElement tile, bool selected, bool hover)
    {
        if (tile is not Border border)
            return;
        var on = selected || hover;
        border.BorderThickness = new Thickness(selected ? 3 : hover ? 2 : 1);
        border.BorderBrush = new SolidColorBrush(on ? Colors.White : Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
    }

    private UIElement OverviewPane()
    {
        var game = CurrentGame();
        var root = new StackPanel();
        if (game == null)
            return root;

        var exe = _launcher?.ResolveExe(game.AppId, game.GameName);
        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var play = ActionButton(UiText.T("Play"), !string.IsNullOrEmpty(exe));
        play.Click += (_, _) =>
        {
            if (_launcher?.Launch(game.AppId, game.GameName) == true)
                Dismissed?.Invoke();
        };
        actions.Children.Add(play);

        var choose = ActionButton(_launcher?.HasManualExe(game.AppId) == true ? UiText.T("Change .exe") : UiText.T("Choose .exe"), true);
        choose.Click += (_, _) => ChooseExecutable(game);
        actions.Children.Add(choose);

        if (_launcher?.HasManualExe(game.AppId) == true)
        {
            var reset = ActionButton(UiText.T("Reset .exe"), true);
            reset.Click += (_, _) =>
            {
                _launcher.ClearManualExe(game.AppId);
                Render();
            };
            actions.Children.Add(reset);
        }

        root.Children.Add(actions);
        root.Children.Add(Label(
            string.IsNullOrEmpty(exe) ? UiText.T("No executable") : exe,
            13, false));

        var details = _overviewAppId == game.AppId ? _overview : _store.Existing(game.AppId);
        if (details != null)
            _overview = details;
        else
            _ = LoadOverviewAsync(game.AppId);

        var meta = new List<string>();
        if (details != null)
        {
            if (details.Developers.Count > 0)
                meta.Add(string.Join(", ", details.Developers));
            if (details.Publishers.Count > 0)
                meta.Add(string.Join(", ", details.Publishers));
            if (!string.IsNullOrWhiteSpace(details.ReleaseDate))
                meta.Add(details.ReleaseDate);
            if (details.Genres.Count > 0)
                meta.Add(string.Join(", ", details.Genres));
        }

        var playtime = HeaderMeta(game);
        if (!string.IsNullOrWhiteSpace(playtime))
            meta.Add(playtime);
        meta.Add(game.Summary);
        root.Children.Add(Label(string.Join("   ", meta), 14, false));

        root.Children.Add(MediaViewer(game, details));

        if (!string.IsNullOrWhiteSpace(details?.ShortDescription))
            root.Children.Add(Label(details.ShortDescription, 16, true));
        if (!string.IsNullOrWhiteSpace(details?.About))
            root.Children.Add(Label(details.About, 14, false));

        return root;
    }

    private UIElement MediaViewer(GameAchievementList game, SteamStoreDetails? details)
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
        _ = LoadMediaImageAsync(game.AppId, current.PreviewUrl, current.FileStem + "-preview.jpg", image);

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
            thumb.Child = thumbImage;
            _ = LoadMediaImageAsync(game.AppId, items[i].PreviewUrl, items[i].FileStem + "-thumb.jpg", thumbImage);
            if (items[i].Movie != null)
            {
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

            thumb.MouseLeftButtonUp += (_, args) =>
            {
                args.Handled = true;
                _mediaIndex = index;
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
        var player = new SteamVideoPlayerWindow(movie.Name, url) { Owner = this };
        player.ShowDialog();
    }

    private void ChooseExecutable(GameAchievementList game)
    {
        var previous = Topmost;
        Topmost = false;
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Executable (*.exe)|*.exe",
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
        try
        {
            var details = await _store.EnsureAsync(appId).ConfigureAwait(false);
            await Dispatcher.InvokeAsync(() =>
            {
                if (_game?.AppId != appId || _nav.Section != PanelSection.Overview)
                    return;
                _overview = details;
                _overviewAppId = appId;
                Render();
            });
        }
        catch (Exception ex)
        {
            Logger.Warn($"Overview {appId}: {ex.Message}");
        }
    }

    private async Task LoadMediaImageAsync(string appId, string url, string fileName, Image image)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;
        try
        {
            var path = await _store.EnsureMediaAsync(appId, url, fileName).ConfigureAwait(false);
            if (path == null)
                return;
            await Dispatcher.InvokeAsync(() => image.Source = LoadArt(path));
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException)
        {
            Logger.Warn($"Overview media {appId}: {ex.Message}");
        }
    }

    private static System.Windows.Controls.Button ActionButton(string text, bool enabled) => new()
    {
        Content = text,
        Margin = new Thickness(0, 0, 8, 8),
        Padding = new Thickness(14, 6, 14, 6),
        IsEnabled = enabled,
        Cursor = enabled ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow
    };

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
                "movie-" + movie.Id,
                movie));
        }

        var shot = 0;
        foreach (var screenshot in details.Screenshots)
        {
            shot++;
            items.Add(new MediaItem(
                "Screenshot " + shot,
                string.IsNullOrWhiteSpace(screenshot.Full) ? screenshot.Thumbnail : screenshot.Full,
                "shot-" + shot,
                null));
        }

        return items;
    }

    private readonly record struct MediaItem(string Title, string PreviewUrl, string FileStem, SteamMovie? Movie);
}
