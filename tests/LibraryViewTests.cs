using System.IO;
using System.Net.Http;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AchievementOverlay;
using SkiaSharp;
using Xunit;

namespace AchievementOverlay.Tests;

public class LibraryViewTests
{
    [Fact]
    public void Library_ShowsRectangularTilesAndUpdatesTheDescriptionAndActionsOnFocus()
    {
        Sta(() =>
        {
            var root = TempRoot();
            try
            {
                WriteStoreDetails(root, "1", "Alpha short", "Alpha full description");
                WriteStoreDetails(root, "2", "Beta short", "Beta full description");
                using var http = new HttpClient();
                var store = new SteamStoreDetailsCache(root, http);
                var window = new OverlayPanelWindow(
                    [Game("1", "Alpha"), Game("2", "Beta")],
                    null,
                    "",
                    false,
                    store: store);
                try
                {
                    Assert.True(window.Library);
                    Assert.Equal(Visibility.Visible, window.LibraryPane.Visibility);
                    Assert.Equal(Visibility.Collapsed, window.HeaderProgress.Visibility);
                    Assert.Equal(Visibility.Visible, window.LibraryHeaderActions.Visibility);
                    Assert.Equal("В архиве 2 игры", window.SubtitleText.Text);
                    var tabBorders = window.Tabs.Children.OfType<Border>().ToList();
                    Assert.All(tabBorders, tab => Assert.Same(System.Windows.Media.Brushes.Transparent, tab.Background));
                    Assert.All(tabBorders, tab => Assert.Equal(30.0, Assert.IsType<TextBlock>(tab.Child).FontSize));
                    var tabs = tabBorders
                        .Select(tab => (tab.Child as TextBlock)?.Text ?? "")
                        .ToArray();
                    Assert.Equal(["Игры", "Архив"], tabs);
                    Assert.Equal(
                        "\uE713",
                        Assert.IsType<TextBlock>(
                            window.LibraryHeaderActions.Children.OfType<System.Windows.Controls.Button>().Single().Content).Text);
                    Assert.Equal(2, window.LibraryTiles.Children.Count);
                    foreach (var tile in window.LibraryTiles.Children.OfType<Border>())
                    {
                        Assert.Equal(144, tile.Height);
                        Assert.Equal(144.0 * 460 / 215, tile.Width, 3);
                        Assert.Equal(new Thickness(0), tile.BorderThickness);
                    }
                    Assert.Equal(new Thickness(0), window.Panel.BorderThickness);

                    Assert.Contains(Texts(window.LibraryDetails), text => text == "Alpha");
                    Assert.Contains(Texts(window.LibraryDetails), text => text == "Alpha full description");
                    Assert.DoesNotContain(Texts(window.LibraryDetails), text => text == "Alpha short");
                    var buttons = ActionButtons(window);
                    Assert.Equal("Играть", buttons[0].Content?.ToString());
                    Assert.Equal("Ачивки", buttons[1].Content?.ToString());
                    Assert.Equal("Полезное", buttons[2].Content?.ToString());
                    Assert.False(buttons[0].IsEnabled);

                    window.Apply(PanelCommand.Right);
                    Assert.Equal("2", window.SelectedAppId);
                    Assert.Contains(Texts(window.LibraryDetails), text => text == "Beta");
                    Assert.Contains(Texts(window.LibraryDetails), text => text == "Beta full description");

                    window.Apply(PanelCommand.Down);
                    Assert.Equal(LibraryFocus.Actions, window.CurrentLibraryFocus);
                    Assert.Equal(LibraryAction.Play, window.CurrentLibraryAction);
                    window.Apply(PanelCommand.Right);
                    Assert.Equal(LibraryAction.Achievements, window.CurrentLibraryAction);
                    window.Apply(PanelCommand.Right);
                    Assert.Equal(LibraryAction.Useful, window.CurrentLibraryAction);
                    window.Apply(PanelCommand.Up);
                    Assert.Equal(LibraryFocus.Games, window.CurrentLibraryFocus);

                    window.Apply(PanelCommand.NextTab);
                    Assert.Equal("Установлено на ПК 0 игр", window.SubtitleText.Text);
                    Assert.Empty(window.LibraryTiles.Children);
                }
                finally
                {
                    window.Close();
                }
            }
            finally
            {
                Directory.Delete(root, true);
            }
        });
    }

    [Fact]
    public void LibraryActionButtons_OpenTheExistingSections_AndBackReturnsToTheSameGame()
    {
        Sta(() =>
        {
            var root = TempRoot();
            try
            {
                using var http = new HttpClient();
                var store = new SteamStoreDetailsCache(root, http);
                var window = new OverlayPanelWindow(
                    [Game("1", "Alpha"), Game("2", "Beta")],
                    null,
                    "",
                    false,
                    store: store);
                try
                {
                    window.Apply(PanelCommand.Right);
                    Assert.Equal("2", window.SelectedAppId);

                    window.Apply(PanelCommand.Down);
                    window.Apply(PanelCommand.Right);
                    window.Apply(PanelCommand.Confirm);
                    Assert.False(window.Library);
                    Assert.Equal(PanelSection.Achievements, window.CurrentSection);

                    window.Apply(PanelCommand.Back);
                    Assert.True(window.Library);
                    Assert.Equal("2", window.SelectedAppId);
                    Assert.Equal(LibraryFocus.Games, window.CurrentLibraryFocus);

                    window.Apply(PanelCommand.Down);
                    window.Apply(PanelCommand.Right);
                    window.Apply(PanelCommand.Right);
                    window.Apply(PanelCommand.Confirm);
                    Assert.False(window.Library);
                    Assert.Equal(PanelSection.Useful, window.CurrentSection);
                }
                finally
                {
                    window.Close();
                }
            }
            finally
            {
                Directory.Delete(root, true);
            }
        });
    }

    [Fact]
    public void LibraryBackground_FollowsFocus_OnlyWhenGameArtworkIsEnabled()
    {
        Sta(() =>
        {
            var root = TempRoot();
            var cacheRoot = Path.Combine(root, "art");
            try
            {
                var image = Png();
                for (var appId = 1; appId <= 2; appId++)
                {
                    var dir = Path.Combine(cacheRoot, appId.ToString());
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(Path.Combine(dir, "background.jpg"), image);
                    File.WriteAllBytes(Path.Combine(dir, "header.jpg"), image);
                }

                using var http = new HttpClient();
                var backgrounds = new GameBackgroundCache(cacheRoot, http);
                var window = new OverlayPanelWindow(
                    [Game("1", "Alpha"), Game("2", "Beta")],
                    null,
                    "",
                    false,
                    useGameBackground: true,
                    backgrounds: backgrounds);
                try
                {
                    Assert.Equal(Visibility.Visible, window.ArtLayer.Visibility);
                    Assert.Equal(
                        Path.Combine(cacheRoot, "1", "background.jpg"),
                        (window.GameArt.Source as BitmapImage)?.UriSource.LocalPath);
                    var frame = Assert.IsType<Grid>(Assert.IsType<Border>(window.LibraryTiles.Children[0]).Child);
                    Assert.Equal(Stretch.Uniform, Assert.Single(frame.Children.OfType<System.Windows.Controls.Image>()).Stretch);
                    Assert.Equal(Visibility.Collapsed, Assert.IsType<Border>(frame.Children[0]).Visibility);

                    window.Apply(PanelCommand.Right);
                    Assert.Equal(
                        Path.Combine(cacheRoot, "2", "background.jpg"),
                        (window.GameArt.Source as BitmapImage)?.UriSource.LocalPath);
                }
                finally
                {
                    window.Close();
                }

                var plain = new OverlayPanelWindow(
                    [Game("1", "Alpha"), Game("2", "Beta")],
                    null,
                    "",
                    false,
                    useGameBackground: false,
                    backgrounds: backgrounds);
                try
                {
                    Assert.Equal(Visibility.Collapsed, plain.ArtLayer.Visibility);
                    Assert.Null(plain.GameArt.Source);
                    Assert.All(
                        plain.LibraryTiles.Children.OfType<Border>(),
                        tile => Assert.Empty(((Grid)tile.Child).Children.OfType<System.Windows.Controls.Image>()));
                    plain.Apply(PanelCommand.Right);
                    Assert.Equal(Visibility.Collapsed, plain.ArtLayer.Visibility);
                    Assert.Null(plain.GameArt.Source);
                }
                finally
                {
                    plain.Close();
                }
            }
            finally
            {
                Directory.Delete(root, true);
            }
        });
    }

    private static GameAchievementList Game(string appId, string name) => new()
    {
        AppId = appId,
        GameName = name,
        Achievements = []
    };

    private static IEnumerable<string> Texts(System.Windows.Controls.Panel panel) =>
        panel.Children.OfType<TextBlock>().Select(block => block.Text);

    private static List<System.Windows.Controls.Button> ActionButtons(OverlayPanelWindow window)
        => window.LibraryActions.Children.OfType<System.Windows.Controls.Button>().ToList();

    private static void WriteStoreDetails(string root, string appId, string shortDescription, string about)
    {
        var dir = Path.Combine(root, appId);
        Directory.CreateDirectory(dir);
        File.WriteAllText(
            Path.Combine(dir, "store-details.json"),
            "{\"" + appId + "\":{\"success\":true,\"data\":{\"short_description\":\""
            + shortDescription + "\",\"about_the_game\":\"" + about + "\"}}}");
    }

    private static string TempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static byte[] Png()
    {
        using var bitmap = new SKBitmap(4, 4);
        bitmap.Erase(SKColors.DarkSlateBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void Sta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
