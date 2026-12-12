using System.Text.Json;
using System.Text.Json.Nodes;
using LegionMarshal.Core.Logging;

namespace LegionMarshal.Core.Config;

/// <summary>
/// Single JSON settings file, modelled on G-Helper's AppConfig: flat keys, profile-specific
/// values use a "_{profile}" suffix (e.g. "fan_curve_turbo"). Writes are atomic (temp file + replace).
/// </summary>
public static class AppConfig
{
    private static readonly object Lock = new();
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private static JsonObject _store = new();
    private static string _path = Paths.ConfigFile;
    private static bool _loaded;

    public static string FilePath => _path;

    /// <summary>Loads the config. A corrupt file is moved aside and replaced with defaults.</summary>
    public static void Load(string? path = null)
    {
        lock (Lock)
        {
            _path = path ?? Paths.ConfigFile;
            _store = new JsonObject();
            _loaded = true;

            if (!File.Exists(_path)) return;

            try
            {
                var node = JsonNode.Parse(File.ReadAllText(_path));
                if (node is JsonObject obj) _store = obj;
                else throw new JsonException("Root is not an object");
            }
            catch (Exception ex)
            {
                var backup = _path + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
                try { File.Move(_path, backup); } catch { /* keep going with defaults */ }
                Logger.Error($"Config was unreadable, moved to {backup}", ex);
            }
        }
    }

    public static bool Exists(string key) { lock (Lock) { EnsureLoaded(); return _store.ContainsKey(key); } }

    public static int Get(string key, int fallback = -1)
    {
        lock (Lock)
        {
            EnsureLoaded();
            try { return _store[key] is JsonValue v && v.TryGetValue<int>(out var i) ? i : fallback; }
            catch { return fallback; }
        }
    }

    public static bool Is(string key) => Get(key, 0) == 1;

    public static string? GetString(string key, string? fallback = null)
    {
        lock (Lock)
        {
            EnsureLoaded();
            return _store[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : fallback;
        }
    }

    public static void Set(string key, int value) => SetNode(key, JsonValue.Create(value));

    public static void Set(string key, bool value) => SetNode(key, JsonValue.Create(value ? 1 : 0));

    public static void Set(string key, string value) => SetNode(key, JsonValue.Create(value));

    public static void Remove(string key)
    {
        lock (Lock)
        {
            EnsureLoaded();
            if (_store.Remove(key)) SaveUnlocked();
        }
    }

    /// <summary>Key for a per-profile value, e.g. ProfileKey("fan_curve", "turbo") = "fan_curve_turbo".</summary>
    public static string ProfileKey(string key, string profile) => $"{key}_{profile}";

    public static string Dump()
    {
        lock (Lock)
        {
            EnsureLoaded();
            return _store.ToJsonString(WriteOptions);
        }
    }

    private static void SetNode(string key, JsonNode? value)
    {
        lock (Lock)
        {
            EnsureLoaded();
            _store[key] = value;
            SaveUnlocked();
        }
    }

    private static void EnsureLoaded()
    {
        if (!_loaded) Load(_path);
    }

    private static void SaveUnlocked()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, _store.ToJsonString(WriteOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.Error("Config save failed", ex);
        }
    }
}
