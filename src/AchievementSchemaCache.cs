using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AchievementOverlay;

/// <summary>
/// One game's schema as it was last copied out of <c>steam_settings</c>. <see cref="Directory"/> is
/// the folder the icon paths in <see cref="Definitions"/> are relative to.
/// </summary>
public sealed class CachedSchema
{
    public required string Directory { get; init; }
    public required List<AchievementDefinition> Definitions { get; init; }
}

/// <summary>
/// A copy of each game's achievement names, descriptions and both icons, kept next to the exe.
/// Players delete the game folder when they finish; the lists and the popup then read this instead,
/// so a finished game still has its text and its pictures.
/// </summary>
public sealed class AchievementSchemaCache
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly string _root;
    private readonly object _gate = new();

    public AchievementSchemaCache(string root)
    {
        _root = root;
    }

    public static AchievementSchemaCache Default { get; } =
        new(Path.Combine(AppContext.BaseDirectory, "cache"));

    public string DirectoryFor(string appId) => Path.Combine(_root, appId);

    /// <summary>
    /// Copies the schema into <c>cache/&lt;appid&gt;/</c> when that copy is missing or older than
    /// the file it came from. A later read of the same schema does not copy every icon again.
    /// </summary>
    public void Remember(string appId, string metadataDir, IReadOnlyList<AchievementDefinition> definitions, string schemaPath)
    {
        if (!IsAppId(appId) || definitions.Count == 0 || string.IsNullOrEmpty(metadataDir))
            return;

        lock (_gate)
        {
            var cacheDir = DirectoryFor(appId);
            var cacheFile = Path.Combine(cacheDir, "achievements.json");
            try
            {
                // A newer file is not enough. An older copy may have stored only the language that
                // was configured then, and the game folder is the only place the other languages
                // can be read back from.
                if (File.Exists(cacheFile) && File.Exists(schemaPath)
                    && File.GetLastWriteTimeUtc(cacheFile) >= File.GetLastWriteTimeUtc(schemaPath)
                    && CoversLanguages(cacheFile, definitions))
                    return;
            }
            catch (IOException)
            {
                return;
            }

            var iconsDir = Path.Combine(cacheDir, "icons");
            Directory.CreateDirectory(iconsDir);

            var stored = new List<AchievementDefinition>(definitions.Count);
            foreach (var definition in definitions)
            {
                if (string.IsNullOrWhiteSpace(definition.Name))
                    continue;

                stored.Add(new AchievementDefinition
                {
                    Name = definition.Name,
                    DisplayName = definition.DisplayName,
                    Description = definition.Description,
                    EnglishName = AchievementMetadata.EnglishDisplayName(definition, definition.Name),
                    Icon = CopyIcon(metadataDir, definition.Icon, iconsDir, definition.Name, gray: false),
                    IconGray = CopyIcon(metadataDir, definition.LockedIconRelative, iconsDir, definition.Name, gray: true)
                });
            }

            if (stored.Count == 0)
                return;

            Directory.CreateDirectory(cacheDir);
            var json = JsonSerializer.Serialize(stored, WriteOptions);
            var temporary = cacheFile + ".tmp";
            File.WriteAllText(temporary, json);
            File.Move(temporary, cacheFile, overwrite: true);
        }
    }

    public CachedSchema? TryLoad(string appId)
    {
        if (!IsAppId(appId))
            return null;

        lock (_gate)
        {
            var dir = DirectoryFor(appId);
            var file = Path.Combine(dir, "achievements.json");
            if (!File.Exists(file))
                return null;

            try
            {
                var definitions = AchievementMetadata.ParseDefinitions(File.ReadAllText(file));
                return definitions.Count == 0 ? null : new CachedSchema { Directory = dir, Definitions = definitions };
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                Logger.Warn($"Achievement cache for appid {appId} could not be read: {ex.Message}");
                return null;
            }
        }
    }

    /// <summary>
    /// True when every non-empty language the live schema carries is already in the cache.
    /// A string where the schema has an object, or an object missing <c>russian</c>, is not.
    /// </summary>
    private static bool CoversLanguages(string cacheFile, IReadOnlyList<AchievementDefinition> source)
    {
        List<AchievementDefinition> cached;
        try
        {
            cached = AchievementMetadata.ParseDefinitions(File.ReadAllText(cacheFile));
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return false;
        }

        var byName = new Dictionary<string, AchievementDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in cached)
        {
            if (!string.IsNullOrWhiteSpace(definition.Name))
                byName.TryAdd(definition.Name, definition);
        }

        foreach (var definition in source)
        {
            if (string.IsNullOrWhiteSpace(definition.Name) || !byName.TryGetValue(definition.Name, out var stored))
                return false;
            if (!Covers(stored.DisplayName, definition.DisplayName) || !Covers(stored.Description, definition.Description))
                return false;
        }

        return true;
    }

    private static bool Covers(JsonElement? stored, JsonElement? source)
    {
        if (source?.ValueKind != JsonValueKind.Object)
            return true;

        if (stored?.ValueKind != JsonValueKind.Object)
            return false;

        foreach (var property in source.Value.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String
                || property.NameEquals("token")
                || string.IsNullOrWhiteSpace(property.Value.GetString()))
                continue;

            var found = false;
            foreach (var cached in stored.Value.EnumerateObject())
            {
                if (cached.Value.ValueKind == JsonValueKind.String
                    && string.Equals(cached.Name, property.Name, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(cached.Value.GetString()))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
                return false;
        }

        return true;
    }

    private static string? CopyIcon(string metadataDir, string? relative, string iconsDir, string achievementName, bool gray)
    {
        var source = AchievementMetadata.ResolveRelativeIcon(relative, metadataDir);
        if (source == null)
            return null;

        var extension = Path.GetExtension(source);
        if (string.IsNullOrEmpty(extension) || extension.Length > 8)
            extension = ".png";

        var stem = UnlockScreenshot.Sanitize(achievementName, "achievement");
        var fileName = (gray ? stem + "_gray" : stem) + extension;
        try
        {
            File.Copy(source, Path.Combine(iconsDir, fileName), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn($"Could not cache icon '{source}': {ex.Message}");
            return null;
        }

        return "icons/" + fileName;
    }

    private static bool IsAppId(string appId) => appId.Length > 0 && appId.All(char.IsAsciiDigit);
}

/// <summary>
/// The schema a list or a popup should use: the game's own <c>steam_settings</c> when it is still
/// there (and that read refreshes the cache), otherwise the cache from the last time it was.
/// </summary>
public static class AchievementSchemas
{
    public static (IReadOnlyList<AchievementDefinition>? Definitions, string Directory) For(
        string appId, GameInfo? game, AchievementSchemaCache? cache)
    {
        if (game != null)
        {
            var loaded = GameCache.LoadDefinitions(game);
            if (loaded != null)
            {
                var dir = Path.GetDirectoryName(game.MetadataPath) ?? "";
                cache?.Remember(appId, dir, loaded, game.MetadataPath);
                return (loaded, dir);
            }
        }

        var cached = cache?.TryLoad(appId);
        return cached == null ? (null, "") : (cached.Definitions, cached.Directory);
    }
}
