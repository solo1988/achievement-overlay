using System.Diagnostics;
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
    private readonly object _environmentGate = new();
    private CoreWebView2Environment? _environment;
    private int _loggedMissing;

    public async Task<(string FinalUrl, string Html)?> FetchAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        var clock = Stopwatch.StartNew();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                Logger.Warn("WebView2: no WPF dispatcher, skipping the hidden browser.");
                return null;
            }

            Logger.Info($"WebView2 {url}: dispatcher entered at {clock.ElapsedMilliseconds} ms");
            if (dispatcher.CheckAccess())
                return await FetchOnUiAsync(url, clock, cancellationToken).ConfigureAwait(true);

            return await dispatcher.InvokeAsync(() => FetchOnUiAsync(url, clock, cancellationToken)).Task.Unwrap().ConfigureAwait(false);
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            if (Interlocked.Exchange(ref _loggedMissing, 1) == 0)
                Logger.Warn($"WebView2 runtime is not installed: {ex.Message}");
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Logger.Warn($"WebView2 {url}: timed out after {clock.ElapsedMilliseconds} ms");
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.Warn($"WebView2 {url}: {ex.Message} after {clock.ElapsedMilliseconds} ms");
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<(string FinalUrl, string Html)?> FetchOnUiAsync(string url, Stopwatch clock, CancellationToken cancellationToken)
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
            Opacity = 1
        };
        var web = new WebView2();
        window.Content = web;
        var step = "window";
        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        total.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnLoaded(object sender, RoutedEventArgs args) => loaded.TrySetResult(true);
            window.Loaded += OnLoaded;
            window.Show();
            if (!window.IsLoaded)
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(12), total.Token).ConfigureAwait(true);
            window.Loaded -= OnLoaded;
            Logger.Info($"WebView2 {url}: window loaded at {clock.ElapsedMilliseconds} ms");

            step = "environment";
            using var init = CancellationTokenSource.CreateLinkedTokenSource(total.Token);
            init.CancelAfter(TimeSpan.FromSeconds(12));
            var environment = await EnvironmentAsync(folder, init.Token).ConfigureAwait(true);
            Logger.Info($"WebView2 {url}: environment ready at {clock.ElapsedMilliseconds} ms");

            step = "ensure";
            await web.EnsureCoreWebView2Async(environment).WaitAsync(init.Token).ConfigureAwait(true);
            Logger.Info($"WebView2 {url}: EnsureCoreWebView2Async done at {clock.ElapsedMilliseconds} ms");

            void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
                => Logger.Info($"WebView2 {url}: NavigationCompleted success={args.IsSuccess} status={args.WebErrorStatus} at {clock.ElapsedMilliseconds} ms");
            web.NavigationCompleted += OnCompleted;
            try
            {
                step = "navigate";
                web.CoreWebView2.Navigate(url);
                Logger.Info($"WebView2 {url}: navigate started at {clock.ElapsedMilliseconds} ms");

                string? firstUrl = null;
                var lastUrl = url;
                var lastLength = 0;
                var lastChallenge = true;
                var lastReady = "";
                step = "poll";
                while (!total.IsCancellationRequested)
                {
                    try
                    {
                        var hrefJson = await web.ExecuteScriptAsync("location.href").WaitAsync(total.Token).ConfigureAwait(true);
                        lastUrl = JsonSerializer.Deserialize<string>(hrefJson) ?? lastUrl;
                        var readyJson = await web.ExecuteScriptAsync("document.readyState").WaitAsync(total.Token).ConfigureAwait(true);
                        lastReady = JsonSerializer.Deserialize<string>(readyJson) ?? lastReady;
                        var htmlJson = await web.ExecuteScriptAsync("document.documentElement.outerHTML").WaitAsync(total.Token).ConfigureAwait(true);
                        var html = JsonSerializer.Deserialize<string>(htmlJson) ?? "";
                        firstUrl ??= lastUrl;
                        lastLength = html.Length;
                        lastChallenge = IsChallenge(html);
                        if (string.Equals(lastReady, "complete", StringComparison.OrdinalIgnoreCase)
                            && !lastChallenge
                            && html.Length > 1000
                            && !string.IsNullOrWhiteSpace(lastUrl)
                            && !lastUrl.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
                        {
                            Logger.Info($"WebView2 {url}: poll first={firstUrl} last={lastUrl} readyState={lastReady} length={lastLength} challenge={lastChallenge} at {clock.ElapsedMilliseconds} ms");
                            Logger.Info($"WebView2 {url}: succeeded at {clock.ElapsedMilliseconds} ms");
                            return (lastUrl, html);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        Logger.Info($"WebView2 {url}: poll retry after {ex.GetType().Name} at {clock.ElapsedMilliseconds} ms");
                    }

                    await Task.Delay(400, total.Token).ConfigureAwait(true);
                }

                Logger.Warn($"WebView2 {url}: poll first={firstUrl} last={lastUrl} readyState={lastReady} length={lastLength} challenge={lastChallenge}");
                total.Token.ThrowIfCancellationRequested();
                return null;
            }
            finally
            {
                web.NavigationCompleted -= OnCompleted;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Logger.Warn($"WebView2 {url}: timed out during {step} after {clock.ElapsedMilliseconds} ms");
            return null;
        }
        finally
        {
            web.Dispose();
            window.Close();
        }
    }

    private async Task<CoreWebView2Environment> EnvironmentAsync(string folder, CancellationToken cancellationToken)
    {
        lock (_environmentGate)
        {
            if (_environment != null)
                return _environment;
        }

        var created = await CoreWebView2Environment.CreateAsync(null, folder).WaitAsync(cancellationToken).ConfigureAwait(true);
        lock (_environmentGate)
            _environment ??= created;
        return _environment;
    }

    private static bool IsChallenge(string? html)
        => UsefulSources.IsClientChallenge(html)
            || (!string.IsNullOrEmpty(html) && (
                html.Contains("Just a moment", StringComparison.OrdinalIgnoreCase)
                || html.Contains("/_fs-ch-", StringComparison.OrdinalIgnoreCase)
                || html.Contains("fst-post-back", StringComparison.OrdinalIgnoreCase)
                || html.Contains("js-challenge", StringComparison.OrdinalIgnoreCase)));
}
