using System.Text.Json;
using Godot;

namespace TonyDuty;

internal static class PetAudioSettings
{
    private sealed record Settings(float Volume = 1f);
    private static bool _loaded;
    private static float _volume = 1f;
    private static bool _warned;
    internal static event Action? Changed;
    internal static string FilePath => ProjectSettings.GlobalizePath("user://mods/TonyDuty/audio.json");
    internal static float Volume { get { EnsureLoaded(); return _volume; } }

    internal static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            Settings? settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
            if (settings is null || !float.IsFinite(settings.Volume))
                throw new InvalidDataException("Invalid pet volume.");
            _volume = Math.Clamp(settings.Volume, 0f, 1f);
        }
        catch (Exception error) { Warn(error); }
    }

    internal static void SetVolume(float volume)
    {
        EnsureLoaded();
        if (!float.IsFinite(volume)) return;
        _volume = Math.Clamp(volume, 0f, 1f);
        Changed?.Invoke();
        try
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new Settings(_volume)));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception error) { Warn(error); }
    }

    private static void Warn(Exception error)
    {
        if (_warned) return;
        _warned = true;
        GD.PushWarning("[TonyDuty] Pet volume settings unavailable: " + error.Message);
    }
}
