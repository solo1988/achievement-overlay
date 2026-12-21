using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace AchievementOverlay;

/// <summary>Fetches a page the way a browser would. Tests supply a fake and never start WebView2.</summary>
public interface IWebViewHtmlFetcher
{
    Task<(string FinalUrl, string Html)?> FetchAsync(string url, CancellationToken cancellationToken = default);
}

/// <summary>
/// Hidden WebView2 for sites that answer a plain HTTP GET with a JavaScript challenge.
/// Navigations are serialized. A missing runtime is logged once and reported as a miss.
/// </summary>
public sealed class WebViewHtmlFetcher : IWebViewHtmlFetcher
{
    public static WebViewHtmlFetcher Shared { get; } = new();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _loggedMissing;

    public async Task<(string FinalUrl, string Html)?> FetchAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                Logger.Warn("WebView2: no WPF dispatcher, skipping the hidden browser.");
                return null;
            }

            if (dispatcher.CheckAccess())
                return await FetchOnUiAsync(url, cancellationToken).ConfigureAwait(true);

            return await dispatcher.InvokeAsync(() => FetchOnUiAsync(url, cancellationToken)).Task.Unwrap().ConfigureAwait(false);
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            if (Interlocked.Exchange(ref _loggedMissing, 1) == 0)
                Logger.Warn($"WebView2 runtime is not installed: {ex.Message}");
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.Warn($"WebView2 {url}: {ex.Message}");
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<(string FinalUrl, string Html)?> FetchOnUiAsync(string url, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AchievementOverlay",
            "WebView2");
        Directory.CreateDirectory(folder);

        var window = new Window
        {
            Width = 1280,
            Height = 800,
            Left = -20000,
            Top = -20000,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            Opacity = 0
        };
        var web = new WebView2();
        window.Content = web;
        window.Show();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(22));

            var environment = await CoreWebView2Environment.CreateAsync(null, folder).WaitAsync(timeout.Token).ConfigureAwait(true);
            await web.EnsureCoreWebView2Async(environment).WaitAsync(timeout.Token).ConfigureAwait(true);

            var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
                => navigated.TrySetResult(args.IsSuccess);
            web.NavigationCompleted += OnCompleted;
            try
            {
                web.CoreWebView2.Navigate(url);
                await navigated.Task.WaitAsync(timeout.Token).ConfigureAwait(true);
            }
            finally
            {
                web.NavigationCompleted -= OnCompleted;
            }

            string html = "";
            var finalUrl = web.Source?.ToString() ?? url;
            for (var attempt = 0; attempt < 24; attempt++)
            {
                var script = await web.ExecuteScriptAsync("document.documentElement.outerHTML").WaitAsync(timeout.Token).ConfigureAwait(true);
                html = JsonSerializer.Deserialize<string>(script) ?? "";
                finalUrl = web.Source?.ToString() ?? finalUrl;
                if (!UsefulSources.IsClientChallenge(html) && html.IndexOf("Just a moment", StringComparison.OrdinalIgnoreCase) < 0)
                    return (finalUrl, html);
                await Task.Delay(400, timeout.Token).ConfigureAwait(true);
            }

            Logger.Warn($"WebView2 {url}: the challenge page did not finish.");
            return null;
        }
        finally
        {
            web.Dispose();
            window.Close();
        }
    }
}
