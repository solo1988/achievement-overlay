using System.IO;
using System.Net.Http;
using System.Runtime.ExceptionServices;
using System.Windows;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class OverlayNameTests
{
    [Fact]
    public void Overview_RendersMoviesAndScreenshotsTwiceWithoutAParentConflict()
    {
        Sta(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "overview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "3280350"));
            File.WriteAllText(Path.Combine(root, "3280350", "store-details.json"), """
                {"3280350":{"success":true,"data":{
                  "short_description":"Short",
                  "about_the_game":"About",
                  "movies":[
                    {"id":1,"name":"Trailer","thumbnail":"https://example.test/t.jpg","hls_h264":"https://example.test/t.m3u8"},
                    {"id":2,"name":"Trailer 2","thumbnail":"https://example.test/t2.jpg","hls_h264":"https://example.test/t2.m3u8"}
                  ],
                  "screenshots":[
                    {"path_thumbnail":"https://example.test/s1.jpg","path_full":"https://example.test/s1f.jpg"},
                    {"path_thumbnail":"https://example.test/s2.jpg","path_full":"https://example.test/s2f.jpg"}
                  ]
                }}}
                """);
            var game = Game("3280350", "Sam");
            var store = new SteamStoreDetailsCache(root, new HttpClient());
            var window = new OverlayPanelWindow([game], null, "", false, store: store);
            try
            {
                window.Apply(PanelCommand.Confirm);
                Assert.Equal(Visibility.Visible, window.DetailPane.Visibility);
                Assert.Equal(2, window.DetailColumn.Width.Value);
                var details = new SteamStoreDetails
                {
                    ShortDescription = "Short",
                    About = "About",
                    Movies =
                    [
                        new SteamMovie { Id = 1, Name = "Trailer", Thumbnail = "https://example.test/t.jpg", Hls = "https://example.test/t.m3u8" },
                        new SteamMovie { Id = 2, Name = "Trailer 2", Thumbnail = "https://example.test/t2.jpg", Hls = "https://example.test/t2.m3u8" }
                    ],
                    Screenshots =
                    [
                        new SteamScreenshot { Thumbnail = "https://example.test/s1.jpg", Full = "https://example.test/s1f.jpg" },
                        new SteamScreenshot { Thumbnail = "https://example.test/s2.jpg", Full = "https://example.test/s2f.jpg" }
                    ]
                };

                var first = window.MediaViewer(game, details);
                var second = window.MediaViewer(game, details);
                Assert.NotNull(first);
                Assert.NotNull(second);
                Assert.NotNull(window.OverviewPaneCore());
                Assert.NotNull(window.OverviewPaneCore());
                Assert.NotNull(window.OverviewDetailCore());
                Assert.NotNull(window.OverviewDetailCore());
                var pane = Assert.IsType<System.Windows.Controls.StackPanel>(window.OverviewPaneCore());
                Assert.IsType<System.Windows.Controls.Border>(pane.Children[0]);
                Assert.IsType<System.Windows.Controls.StackPanel>(pane.Children[1]);
                var detail = Assert.IsType<System.Windows.Controls.StackPanel>(window.OverviewDetailCore());
                Assert.Contains(detail.Children.OfType<System.Windows.Controls.TextBlock>(), block => block.Text == "Short");
                Assert.Contains(detail.Children.OfType<System.Windows.Controls.TextBlock>(), block => block.Text == "About");
                Assert.IsType<System.Windows.Controls.StackPanel>(detail.Children[detail.Children.Count - 1]);
                var left = Assert.IsType<System.Windows.Controls.StackPanel>(window.Cards.Children[0]);
                Assert.IsType<System.Windows.Controls.Border>(left.Children[0]);
                var right = Assert.IsType<System.Windows.Controls.StackPanel>(window.Detail.Children[0]);
                Assert.IsType<System.Windows.Controls.StackPanel>(right.Children[right.Children.Count - 1]);
            }
            finally
            {
                window.Close();
                Directory.Delete(root, true);
            }
        });
    }

    [Fact]
    public void TrailerPlayer_StopScriptPausesAndClearsTheVideo()
    {
        Assert.Contains("pause()", SteamVideoPlayerWindow.StopScript);
        Assert.Contains("removeAttribute('src')", SteamVideoPlayerWindow.StopScript);
        Assert.Contains("load()", SteamVideoPlayerWindow.StopScript);
        Assert.Contains("destroy()", SteamVideoPlayerWindow.StopScript);
        Assert.Contains("__hls", SteamVideoPlayerWindow.PlayerHtml("https://example.test/t.m3u8"));
    }

    [Fact]
    public void Overview_PlayGameAndScreenshotViewerStayOnTheSelectedShot()
    {
        Sta(() =>
        {
            var game = Game("3280350", "Sam");
            var window = new OverlayPanelWindow([game], null, "", false);
            try
            {
                window.Apply(PanelCommand.Confirm);
                window.OpenScreenshotViewer(game,
                [
                    new SteamScreenshot { Full = "https://example.test/a.jpg" },
                    new SteamScreenshot { Full = "https://example.test/b.jpg" }
                ], 0);
                Assert.True(window.ScreenshotViewerOpen);
                Assert.Equal(0, window.ScreenshotViewerIndex);
                window.Apply(PanelCommand.Right);
                Assert.Equal(1, window.ScreenshotViewerIndex);
                window.Apply(PanelCommand.NextTab);
                Assert.Equal(0, window.ScreenshotViewerIndex);
                window.Apply(PanelCommand.Back);
                Assert.False(window.ScreenshotViewerOpen);

                window.Apply(PanelCommand.PlayGame);
                Assert.False(window.ScreenshotViewerOpen);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void ApplyNames_KeepsTheLibrarySelectionAndUpdatesTheOpenGame()
    {
        Sta(() =>
        {
            var alpha = Game("1", "Alpha");
            var zulu = Game("2", "Zulu");
            var library = new OverlayPanelWindow(new[] { alpha, zulu }, null, "", false);
            try
            {
                Assert.Equal("1", library.SelectedAppId);
                library.ApplyNames(new Dictionary<string, string>
                {
                    ["1"] = "Zulu Prime",
                    ["2"] = "Alpha Prime"
                });
                Assert.Equal("1", library.SelectedAppId);
            }
            finally
            {
                library.Close();
            }

            var open = new OverlayPanelWindow(new[] { alpha }, alpha, "", false);
            try
            {
                open.ApplyNames(new Dictionary<string, string> { ["1"] = "Hades" });
                Assert.Equal("Hades", open.TitleText.Text);
                Assert.Equal("1", open.SelectedAppId);
            }
            finally
            {
                open.Close();
            }
        });
    }

    private static GameAchievementList Game(string appId, string name) => new()
    {
        AppId = appId,
        GameName = name,
        Achievements = []
    };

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
