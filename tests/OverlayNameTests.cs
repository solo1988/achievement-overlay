using System.Runtime.ExceptionServices;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class OverlayNameTests
{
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
