using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace AchievementOverlay;

public partial class SteamVideoPlayerWindow : Window
{
    private readonly string _hlsUrl;

    public SteamVideoPlayerWindow(string title, string hlsUrl)
    {
        _hlsUrl = hlsUrl;
        InitializeComponent();
        TitleText.Text = title;
        CloseButton.Content = UiText.T("Close");
        Loaded += async (_, _) => await StartAsync();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    private async Task StartAsync()
    {
        try
        {
            await Player.EnsureCoreWebView2Async();
            Player.NavigateToString(PlayerHtml(_hlsUrl));
        }
        catch (Exception ex)
        {
            Logger.Warn($"Trailer player: {ex.Message}");
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    internal static string PlayerHtml(string hlsUrl)
    {
        var hls = ReadHls();
        var source = System.Net.WebUtility.HtmlEncode(hlsUrl);
        return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><style>" +
               "html,body{margin:0;background:#101218;height:100%;}" +
               "video{width:100%;height:100%;background:#000;}" +
               "</style></head><body>" +
               "<video id=\"v\" controls autoplay playsinline></video>" +
               "<script>" + hls + "</script>" +
               "<script>" +
               "var url=\"" + source.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\";" +
               "var video=document.getElementById('v');" +
               "if(window.Hls&&Hls.isSupported()){var h=new Hls();h.loadSource(url);h.attachMedia(video);}" +
               "else{video.src=url;}" +
               "</script></body></html>";
    }

    private static string ReadHls()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AchievementOverlay.hls.min.js");
        if (stream == null)
            return "";
        using (stream)
        using (var reader = new StreamReader(stream))
            return reader.ReadToEnd();
    }
}
