using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AchievementOverlay;

/// <summary>What a sync attempt needs from config, read at send time so a settings change applies to the next try.</summary>
public readonly record struct AchievementSyncSettings(bool Enabled, string Endpoint, int UserId, int OffsetHours);

/// <summary>
/// The JSON body the server already accepted from the old listener:
/// <c>{ appid, achievement_name, obtained_time, user_id }</c>.
/// Property names are fixed; the app's camelCase config options must not rename them.
/// </summary>
public sealed class AchievementSyncPayload
{
    [JsonPropertyName("appid")]
    public int AppId { get; init; }

    [JsonPropertyName("achievement_name")]
    public required string AchievementName { get; init; }

    [JsonPropertyName("obtained_time")]
    public long ObtainedTime { get; init; }

    [JsonPropertyName("user_id")]
    public int UserId { get; init; }
}

public interface IAchievementSyncTransport
{
    /// <summary>Posts the JSON body and returns the HTTP status code. Throws when the network itself fails.</summary>
    Task<int> PostAsync(string endpoint, string json, CancellationToken cancellationToken);
}

public sealed class HttpAchievementSyncTransport : IAchievementSyncTransport
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(20) };

    public async Task<int> PostAsync(string endpoint, string json, CancellationToken cancellationToken)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await Client.PostAsync(endpoint, content, cancellationToken).ConfigureAwait(false);
        return (int)response.StatusCode;
    }
}

/// <summary>
/// Turns an unlock into the POST the old websocket listener used to make, without blocking the
/// popup. <c>obtained_time</c> is the file's <c>earned_time</c> plus the configured number of hours
/// (three, unless the user says otherwise). A non-200 answer and a network failure are the same
/// outcome: try a few times, then leave the unlock on disk and try again later. An achievement the
/// server has already accepted is not sent again, including after a restart.
/// </summary>
public static class AchievementSync
{
    public const int AttemptsPerCycle = 4;

    private static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = null
    };

    public static bool TryParseAppId(string? appId, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(appId))
            return false;

        return int.TryParse(appId.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
    }

    public static bool IsUsableEndpoint(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    public static string EndpointOrDefault(string? value) =>
        string.IsNullOrWhiteSpace(value) ? AppDefaults.RemoteSyncEndpoint : value.Trim();

    public static long ObtainedTime(long earnedUnix, int offsetHours) =>
        earnedUnix + (long)offsetHours * 3600L;

    public static AchievementSyncPayload Create(int appId, string achievementName, long earnedUnix, int userId, int offsetHours) =>
        new()
        {
            AppId = appId,
            AchievementName = achievementName,
            ObtainedTime = ObtainedTime(earnedUnix, offsetHours),
            UserId = userId
        };

    public static string Serialize(AchievementSyncPayload payload) =>
        JsonSerializer.Serialize(payload, PayloadJson);
}

public sealed class AchievementSyncService : IDisposable
{
    private static readonly JsonSerializerOptions StoreJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly Func<AchievementSyncSettings> _settings;
    private readonly IAchievementSyncTransport _transport;
    private readonly string _storePath;
    private readonly Func<int, TimeSpan> _retryDelay;
    private readonly int _attempts;
    private readonly object _gate = new();
    private readonly HashSet<string> _inFlight = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _shutdown = new();

    private SyncState _state;
    private System.Threading.Timer? _timer;
    private int _disposed;

    public static string DefaultStorePath => Path.Combine(AppContext.BaseDirectory, "achievement-sync.json");

    public AchievementSyncService(
        Func<AchievementSyncSettings> settings,
        IAchievementSyncTransport transport,
        string storePath,
        Func<int, TimeSpan>? retryDelay = null,
        int attempts = AchievementSync.AttemptsPerCycle)
    {
        _settings = settings;
        _transport = transport;
        _storePath = storePath;
        _retryDelay = retryDelay ?? (attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)));
        _attempts = Math.Max(1, attempts);
        _state = Load(storePath);
    }

    /// <summary>
    /// Starts the periodic resend of anything a previous run could not deliver. Safe to skip in a
    /// test that drives <see cref="SendNewAsync"/> itself.
    /// </summary>
    public void Start()
    {
        if (_disposed != 0)
            return;

        _timer = new System.Threading.Timer(_ =>
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;

            _ = FlushAsync();
        }, null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(60));

        _ = FlushAsync();
    }

    /// <summary>Returns immediately. The popup path must not wait on the network.</summary>
    public void NotifyUnlocked(string appId, string achievementName, long earnedTime)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await SendNewAsync(appId, achievementName, earnedTime).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.Error($"Remote sync: {ex.Message}");
            }
        });
    }

    internal async Task SendNewAsync(string appId, string achievementName, long earnedTime)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        var settings = _settings();
        if (!settings.Enabled)
        {
            Logger.Info($"Remote sync is off; not sending appid={appId} name={achievementName}");
            return;
        }

        if (string.IsNullOrWhiteSpace(achievementName) || !AchievementSync.TryParseAppId(appId, out var numeric))
        {
            Logger.Warn($"Remote sync skipped an unlock it cannot post: appid='{appId}', name='{achievementName}'");
            return;
        }

        var key = Key(numeric, achievementName);
        lock (_gate)
        {
            if (_state.WasSent(key))
            {
                Logger.Info($"Remote sync already sent appid={numeric} name={achievementName}");
                return;
            }

            _state.EnqueueOrUpdate(numeric, achievementName, earnedTime);
            SaveNoLock();

            if (!_inFlight.Add(key))
            {
                Logger.Info($"Remote sync already waiting on appid={numeric} name={achievementName}");
                return;
            }
        }

        try
        {
            await Deliver(numeric, achievementName).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
                _inFlight.Remove(key);
        }
    }

    internal async Task FlushAsync()
    {
        try
        {
            await FlushCore().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Shutting down. Whatever is still pending stays in the file.
        }
        catch (Exception ex)
        {
            Logger.Error($"Remote sync flush: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _shutdown.Cancel();
        _timer?.Dispose();
    }

    private async Task FlushCore()
    {
        if (Volatile.Read(ref _disposed) != 0 || !_settings().Enabled)
            return;

        List<(int AppId, string Name)> batch;
        lock (_gate)
        {
            batch = new List<(int, string)>();
            foreach (var item in _state.Pending.ToList())
            {
                var key = Key(item.AppId, item.AchievementName);
                if (_inFlight.Add(key))
                    batch.Add((item.AppId, item.AchievementName));
            }
        }

        try
        {
            foreach (var (appId, name) in batch)
                await Deliver(appId, name).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                foreach (var (appId, name) in batch)
                    _inFlight.Remove(Key(appId, name));
            }
        }
    }

    private async Task Deliver(int appId, string achievementName)
    {
        for (var attempt = 1; attempt <= _attempts; attempt++)
        {
            if (_shutdown.IsCancellationRequested)
                return;

            string endpoint;
            string json;
            lock (_gate)
            {
                var settings = _settings();
                if (!settings.Enabled)
                    return;

                var item = _state.FindPending(appId, achievementName);
                if (item == null)
                    return;

                endpoint = AchievementSync.EndpointOrDefault(settings.Endpoint);
                if (!AchievementSync.IsUsableEndpoint(endpoint))
                {
                    Logger.Warn($"Remote sync endpoint is not an http(s) address; holding appid={appId} name={achievementName}");
                    return;
                }

                json = AchievementSync.Serialize(AchievementSync.Create(
                    appId, achievementName, item.EarnedTime, settings.UserId, settings.OffsetHours));
            }

            try
            {
                var code = await _transport.PostAsync(endpoint, json, _shutdown.Token).ConfigureAwait(false);
                if (code == 200)
                {
                    lock (_gate)
                    {
                        _state.MarkSent(appId, achievementName);
                        SaveNoLock();
                    }

                    Logger.Info($"Remote sync sent appid={appId} name={achievementName}");
                    return;
                }

                Logger.Warn($"Remote sync HTTP {code} for appid={appId} name={achievementName}, attempt {attempt}/{_attempts}");
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Logger.Warn($"Remote sync error for appid={appId} name={achievementName}, attempt {attempt}/{_attempts}: {ex.Message}");
            }

            if (attempt < _attempts)
            {
                try
                {
                    await Task.Delay(_retryDelay(attempt), _shutdown.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        Logger.Warn($"Remote sync will retry later: appid={appId} name={achievementName}");
    }

    private static string Key(int appId, string achievementName) => $"{appId}|{achievementName}";

    private void SaveNoLock()
    {
        try
        {
            var directory = Path.GetDirectoryName(_storePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var json = JsonSerializer.Serialize(_state, StoreJson);
            var temporary = _storePath + ".tmp";
            File.WriteAllText(temporary, json);
            File.Move(temporary, _storePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn($"Could not save the remote-sync queue: {ex.Message}");
        }
    }

    private static SyncState Load(string path)
    {
        if (!File.Exists(path))
            return new SyncState();

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<SyncState>(json, StoreJson) ?? new SyncState();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Logger.Warn($"Achievement sync queue is unreadable ({ex.Message}); starting a new one.");
            try
            {
                File.Move(path, path + ".bad", overwrite: true);
            }
            catch (IOException)
            {
                // Leaving the bad file in place is better than failing to start.
            }

            return new SyncState();
        }
    }

    private sealed class SyncState
    {
        public List<SentRecord> Sent { get; set; } = new();
        public List<PendingRecord> Pending { get; set; } = new();

        public bool WasSent(string key) =>
            Sent.Any(record => Key(record.AppId, record.AchievementName) == key);

        public PendingRecord? FindPending(int appId, string achievementName) =>
            Pending.FirstOrDefault(record => record.AppId == appId
                && string.Equals(record.AchievementName, achievementName, StringComparison.Ordinal));

        public void EnqueueOrUpdate(int appId, string achievementName, long earnedTime)
        {
            var existing = FindPending(appId, achievementName);
            if (existing != null)
            {
                existing.EarnedTime = earnedTime;
                return;
            }

            Pending.Add(new PendingRecord
            {
                AppId = appId,
                AchievementName = achievementName,
                EarnedTime = earnedTime
            });
        }

        public void MarkSent(int appId, string achievementName)
        {
            Pending.RemoveAll(record => record.AppId == appId
                && string.Equals(record.AchievementName, achievementName, StringComparison.Ordinal));

            if (!WasSent(Key(appId, achievementName)))
            {
                Sent.Add(new SentRecord
                {
                    AppId = appId,
                    AchievementName = achievementName
                });
            }
        }
    }

    private sealed class SentRecord
    {
        public int AppId { get; set; }
        public string AchievementName { get; set; } = "";
    }

    private sealed class PendingRecord
    {
        public int AppId { get; set; }
        public string AchievementName { get; set; } = "";
        public long EarnedTime { get; set; }
    }
}
