using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AchievementOverlay;

public partial class OverlayPanelWindow
{
    private const double LibraryTileHeight = 144;
    private const double LibraryTileAspect = 460.0 / 215.0;
    private const double LibraryTileWidth = LibraryTileHeight * LibraryTileAspect;

    private FrameworkElement? _libraryActions;

    private static readonly Color[] LibraryTilePalette =
    [
        Color.FromRgb(0x24, 0x30, 0x47),
        Color.FromRgb(0x3A, 0x2A, 0x4D),
        Color.FromRgb(0x1F, 0x3B, 0x3A),
        Color.FromRgb(0x49, 0x35, 0x2A),
        Color.FromRgb(0x2B, 0x2F, 0x52),
        Color.FromRgb(0x3E, 0x24, 0x38)
    ];

    internal LibraryAction CurrentLibraryAction => _nav.Action;

    internal LibraryFocus CurrentLibraryFocus => _nav.Focus;

    internal PanelSection CurrentSection => _nav.Section;

    private void RenderLibrary()
    {
        _libraryActions = null;
        if (_cards.Count == 0)
        {
            LibraryDetails.Children.Add(Label(
                UiText.T("No games found. Add a game, or run it once so its GSE Saves folder appears, then try again."),
                18,
                true));
            _selected = null;
            return;
        }

        var selected = Math.Clamp(_nav.Index, 0, _cards.Count - 1);
        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            var game = card.Game;
            if (game == null)
                continue;
            var tile = LibraryTile(card, selected: i == selected, hovered: false);
            BindLibraryPointer(tile, i, game.AppId);
            if (i == selected)
                _selected = tile;
            LibraryTiles.Children.Add(tile);
        }

        var current = _cards[selected].Game;
        if (current != null)
            RenderLibraryDetails(current);
    }

    private void OnLibraryWheel(object sender, MouseWheelEventArgs e)
    {
        if (LibraryScroll.ScrollableWidth <= 0)
            return;
        var delta = e.Delta / 120.0 * 160.0;
        LibraryScroll.ScrollToHorizontalOffset(
            Math.Clamp(LibraryScroll.HorizontalOffset - delta, 0, LibraryScroll.ScrollableWidth));
        e.Handled = true;
    }

    private Border LibraryTile(OverlayCard card, bool selected, bool hovered)
    {
        var game = card.Game!;
        var frame = new Grid
        {
            Width = LibraryTileWidth,
            Height = LibraryTileHeight,
            ClipToBounds = true
        };

        var fallback = new Border
        {
            Background = LibraryPlaceholderBrush(game.AppId),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = game.GameName,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                MaxWidth = LibraryTileWidth - 24,
                MaxHeight = LibraryTileHeight - 24,
                Margin = new Thickness(12)
            }
        };
        frame.Children.Add(fallback);

        if (_useGameBackground)
        {
            var cover = new Image
            {
                Stretch = Stretch.Uniform,
                Tag = game.AppId
            };
            RenderOptions.SetBitmapScalingMode(cover, BitmapScalingMode.HighQuality);
            var cached = _backgrounds.ExistingHeader(game.AppId);
            if (cached != null)
            {
                cover.Source = LoadArt(cached);
                if (cover.Source != null)
                    fallback.Visibility = Visibility.Collapsed;
            }
            else
            {
                _ = LoadHeaderAsync(
                    game.AppId,
                    cover,
                    () => fallback.Visibility = Visibility.Collapsed);
            }
            frame.Children.Add(cover);
        }

        var scale = selected ? 1.05 : hovered ? 1.02 : 1.0;
        var tile = new Border
        {
            Width = LibraryTileWidth,
            Height = LibraryTileHeight,
            Margin = new Thickness(0, 0, 14, 0),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(0),
            BorderBrush = Brushes.Transparent,
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x10, 0x12, 0x18)),
            ClipToBounds = true,
            Cursor = System.Windows.Input.Cursors.Hand,
            Opacity = selected ? 1.0 : hovered ? 0.95 : 0.84,
            Child = frame,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(scale, scale),
            Tag = game.AppId
        };
        RoundClip(tile, 12);
        return tile;
    }

    private static Brush LibraryPlaceholderBrush(string appId)
    {
        uint hash = 2166136261;
        foreach (var character in appId)
        {
            hash ^= character;
            hash *= 16777619;
        }

        var first = LibraryTilePalette[(int)(hash % (uint)LibraryTilePalette.Length)];
        var second = LibraryTilePalette[(int)((hash / 7 + 3) % (uint)LibraryTilePalette.Length)];
        return new LinearGradientBrush(first, second, 45);
    }

    private void RenderLibraryDetails(GameAchievementList game)
    {
        LibraryDetails.Children.Add(Label(game.GameName, 34, true));

        var meta = game.Summary;
        var extra = HeaderMeta(game);
        if (!string.IsNullOrWhiteSpace(extra))
            meta += "   " + extra;
        LibraryDetails.Children.Add(Label(meta, 14, false));

        var details = LibraryStoreDetails(game);
        var descriptionText = string.IsNullOrWhiteSpace(details?.About)
            ? details?.ShortDescription
            : details.About;
        if (!string.IsNullOrWhiteSpace(descriptionText))
        {
            var description = Label(descriptionText, 16, false);
            description.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            description.MaxWidth = 1200;
            description.Margin = new Thickness(0, 8, 0, 0);
            LibraryDetails.Children.Add(description);
        }
        else if (_libraryDetailsLoadingAppId == game.AppId)
        {
            LibraryDetails.Children.Add(Label(UiText.T("Loading from Steam…"), 14, false));
        }

        var actions = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0)
        };
        actions.Children.Add(LibraryActionButton(
            LibraryAction.Play,
            UiText.T("Play"),
            _launcher?.HasExe(game.AppId, game.GameName) == true));
        actions.Children.Add(LibraryActionButton(LibraryAction.Achievements, UiText.T("Ачивки"), true));
        actions.Children.Add(LibraryActionButton(LibraryAction.Useful, UiText.T("Полезное"), true));
        LibraryDetails.Children.Add(actions);
        _libraryActions = actions;
    }

    private System.Windows.Controls.Button LibraryActionButton(LibraryAction action, string label, bool enabled)
    {
        var focused = _nav.Focus == LibraryFocus.Actions && _nav.Action == action;
        var button = ActionButton(label, enabled, primary: focused);
        button.FontSize = 16;
        button.Padding = new Thickness(28, 12, 28, 12);
        button.Margin = new Thickness(0, 0, 12, 0);
        if (!enabled)
            button.ToolTip = UiText.T("No executable");
        button.Click += (_, _) =>
        {
            _hoverSelectGeneration++;
            _nav = _nav with { Focus = LibraryFocus.Actions, Action = action };
            if (action == LibraryAction.Play)
            {
                LaunchLibraryGame();
                return;
            }
            OpenLibrarySection(action);
            Render();
        };
        return button;
    }

    private void LaunchLibraryGame()
    {
        if (!_nav.Library || _nav.Index < 0 || _nav.Index >= _cards.Count)
            return;
        var game = _cards[_nav.Index].Game;
        if (game != null && _launcher?.Launch(game.AppId, game.GameName) == true)
            Dismissed?.Invoke();
    }

    private SteamStoreDetails? LibraryStoreDetails(GameAchievementList game)
    {
        if (_libraryDetailsAppId == game.AppId)
            return _libraryDetails;

        var cached = _store.Existing(game.AppId);
        if (cached != null)
        {
            _libraryDetails = cached;
            _libraryDetailsAppId = game.AppId;
            _libraryDetailsFailedAppId = null;
            return cached;
        }

        if (_libraryDetailsFailedAppId == game.AppId)
            return null;

        if (IsLoaded && _libraryDetailsLoadingAppId != game.AppId)
            _ = LoadLibraryDetailsAsync(game.AppId);
        return null;
    }

    private async Task LoadLibraryDetailsAsync(string appId)
    {
        _libraryDetailsLoadingAppId = appId;
        try
        {
            var details = await _store.EnsureAsync(appId).ConfigureAwait(false);
            await Dispatcher.InvokeAsync(() => ApplyLibraryDetails(appId, details));
        }
        catch (Exception ex)
        {
            Logger.Error($"Library details {appId}: {ex}");
            await Dispatcher.InvokeAsync(() => ApplyLibraryDetails(appId, null));
        }
    }

    private void ApplyLibraryDetails(string appId, SteamStoreDetails? details)
    {
        if (_libraryDetailsLoadingAppId == appId)
            _libraryDetailsLoadingAppId = null;
        if (!IsLoaded || !_nav.Library || SelectedAppId != appId)
            return;

        if (details == null)
        {
            _libraryDetails = null;
            _libraryDetailsAppId = null;
            _libraryDetailsFailedAppId = appId;
        }
        else
        {
            _libraryDetails = details;
            _libraryDetailsAppId = appId;
            _libraryDetailsFailedAppId = null;
        }
        Render();
    }
}
