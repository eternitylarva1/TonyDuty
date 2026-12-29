using System.Globalization;
using System.Text.Json;
using Godot;

namespace TonyDuty;

/// <summary>
/// 主设置（静态属性）：桌宠停驻 / 事件冲刺 / 台词频率 / 好感影响 / 显示档位 / 事件总开关 / 事件频率 / 音量。
/// BaseLib 在时，TonyModConfig 把这些属性直接绑到模组配置面板；BaseLib 不在时这些属性照样生效（默认值）。
/// 存 user://mods/TonyDuty/settings.json（只在值变化时写盘）。
/// </summary>
internal static class TonySettings
{
    private static int _petRestPercent = 60;
    private static int _petRestMinSeconds = 3;
    private static int _petRestMaxSeconds = 8;
    private static bool _eventSprint = true;
    private static int _speechPercent = 100;
    private static bool _favorAffectsEvents = true;
    private static bool _showTier = true;
    private static bool _eventsMaster = true;
    private static int _eventFreqPercent = 100;
    private static int _volumePercent = 100;
    private static bool _loaded;

    private sealed class FileModel
    {
        public int PetRestPercent { get; set; } = 60;
        public int PetRestMinSeconds { get; set; } = 3;
        public int PetRestMaxSeconds { get; set; } = 8;
        public bool EventSprint { get; set; } = true;
        public int SpeechPercent { get; set; } = 100;
        public bool FavorAffectsEvents { get; set; } = true;
        public bool ShowTier { get; set; } = true;
        public bool EventsMaster { get; set; } = true;
        public int EventFreqPercent { get; set; } = 100;
        public int VolumePercent { get; set; } = 100;
    }

    private static string FilePath => ProjectSettings.GlobalizePath("user://mods/TonyDuty/settings.json");

    /// <summary>百分比：随机移动（走路）时间占比。0 = 一直停驻；100 = 不设停驻。</summary>
    internal static int PetRestPercent
    {
        get { EnsureLoaded(); return _petRestPercent; }
        set
        {
            EnsureLoaded();
            int next = Math.Clamp(value, 0, 100);
            if (next == _petRestPercent) return;
            _petRestPercent = next;
            Save();
        }
    }

    internal static int PetRestMinSeconds
    {
        get { EnsureLoaded(); return _petRestMinSeconds; }
        set
        {
            EnsureLoaded();
            int next = Math.Clamp(value, 1, 20);
            if (next == _petRestMinSeconds) return;
            _petRestMinSeconds = next;
            Save();
        }
    }

    internal static int PetRestMaxSeconds
    {
        get { EnsureLoaded(); return _petRestMaxSeconds; }
        set
        {
            EnsureLoaded();
            int next = Math.Clamp(value, 1, 25);
            if (next == _petRestMaxSeconds) return;
            _petRestMaxSeconds = next;
            Save();
        }
    }

    internal static bool EventSprint
    {
        get { EnsureLoaded(); return _eventSprint; }
        set { EnsureLoaded(); if (value == _eventSprint) return; _eventSprint = value; Save(); }
    }

    internal static int SpeechPercent
    {
        get { EnsureLoaded(); return _speechPercent; }
        set
        {
            EnsureLoaded();
            int next = Math.Clamp(value, 0, 100);
            if (next == _speechPercent) return;
            _speechPercent = next;
            Save();
        }
    }

    internal static bool FavorAffectsEvents
    {
        get { EnsureLoaded(); return _favorAffectsEvents; }
        set { EnsureLoaded(); if (value == _favorAffectsEvents) return; _favorAffectsEvents = value; Save(); }
    }

    internal static bool ShowTier
    {
        get { EnsureLoaded(); return _showTier; }
        set { EnsureLoaded(); if (value == _showTier) return; _showTier = value; Save(); }
    }

    internal static bool EventsMaster
    {
        get { EnsureLoaded(); return _eventsMaster; }
        set { EnsureLoaded(); if (value == _eventsMaster) return; _eventsMaster = value; Save(); }
    }

    internal static int EventFreqPercent
    {
        get { EnsureLoaded(); return _eventFreqPercent; }
        set
        {
            EnsureLoaded();
            int next = Math.Clamp(value, 0, 100);
            if (next == _eventFreqPercent) return;
            _eventFreqPercent = next;
            Save();
        }
    }

    internal static int VolumePercent
    {
        get { EnsureLoaded(); return _volumePercent; }
        set
        {
            EnsureLoaded();
            int next = Math.Clamp(value, 0, 100);
            if (next == _volumePercent) return;
            _volumePercent = next;
            Save();
        }
    }

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            FileModel? saved = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(FilePath));
            if (saved is null) return;
            _petRestPercent = Math.Clamp(saved.PetRestPercent, 0, 100);
            _petRestMinSeconds = Math.Clamp(saved.PetRestMinSeconds, 1, 20);
            _petRestMaxSeconds = Math.Clamp(Math.Max(saved.PetRestMaxSeconds, saved.PetRestMinSeconds), 1, 25);
            _eventSprint = saved.EventSprint;
            _speechPercent = Math.Clamp(saved.SpeechPercent, 0, 100);
            _favorAffectsEvents = saved.FavorAffectsEvents;
            _showTier = saved.ShowTier;
            _eventsMaster = saved.EventsMaster;
            _eventFreqPercent = Math.Clamp(saved.EventFreqPercent, 0, 100);
            _volumePercent = Math.Clamp(saved.VolumePercent, 0, 100);
        }
        catch { }
    }

    private static void Save()
    {
        try
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            var model = new FileModel
            {
                PetRestPercent = _petRestPercent, PetRestMinSeconds = _petRestMinSeconds,
                PetRestMaxSeconds = _petRestMaxSeconds, EventSprint = _eventSprint,
                SpeechPercent = _speechPercent, FavorAffectsEvents = _favorAffectsEvents,
                ShowTier = _showTier, EventsMaster = _eventsMaster,
                EventFreqPercent = _eventFreqPercent, VolumePercent = _volumePercent
            };
            File.WriteAllText(temp, JsonSerializer.Serialize(model));
            File.Move(temp, path, overwrite: true);
        }
        catch { }
    }
}
