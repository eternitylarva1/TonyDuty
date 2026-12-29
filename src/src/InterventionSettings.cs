using System.Text.Json;
using Godot;

namespace TonyDuty;

/// <summary>
/// 设置：时间节点的开关与触发概率，事件的开关（条件事件另有自身概率）。
/// 存 user://mods/TonyDuty/interventions.json。
/// </summary>
internal static class InterventionSettings
{
    internal sealed class NodeEntry
    {
        public bool Enabled { get; set; } = true;
        public float Chance { get; set; } = 0.2f;
    }

    internal sealed class EventEntry
    {
        public bool Enabled { get; set; } = true;
        public float Chance { get; set; } = 1f;
    }

    private sealed class FileModel
    {
        public Dictionary<string, NodeEntry> Nodes { get; set; } = new();
        public Dictionary<string, EventEntry> Events { get; set; } = new();
    }

    private static readonly Dictionary<string, NodeEntry> NodeValues = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, EventEntry> EventValues = new(StringComparer.Ordinal);
    private static bool _loaded;
    private static bool _warned;

    internal static event Action? Changed;

    private static string FilePath => ProjectSettings.GlobalizePath("user://mods/TonyDuty/interventions.json");

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        foreach (TriggerPool.NodeDef n in TriggerPool.Nodes)
            NodeValues[n.Id] = new NodeEntry { Enabled = true, Chance = n.DefaultChance };
        foreach (TriggerPool.EventDef e in TriggerPool.Events)
            EventValues[e.Id] = new EventEntry { Enabled = true, Chance = e.DefaultChance };
        try
        {
            if (!File.Exists(FilePath)) return;
            FileModel? saved = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(FilePath));
            if (saved is null) return;
            foreach (TriggerPool.NodeDef n in TriggerPool.Nodes)
            {
                if (saved.Nodes.TryGetValue(n.Id, out NodeEntry? entry) && entry is not null && NodeValues.TryGetValue(n.Id, out NodeEntry? target))
                {
                    target.Enabled = entry.Enabled;
                    target.Chance = Clamp(entry.Chance, n.DefaultChance);
                }
            }
            foreach (TriggerPool.EventDef e in TriggerPool.Events)
            {
                if (saved.Events.TryGetValue(e.Id, out EventEntry? entry) && entry is not null && EventValues.TryGetValue(e.Id, out EventEntry? target))
                {
                    target.Enabled = entry.Enabled;
                    target.Chance = Clamp(entry.Chance, e.DefaultChance);
                }
            }
        }
        catch (Exception error) { Warn(error); }
    }

    private static float Clamp(float value, float fallback)
        => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : fallback;

    internal static bool NodeEnabled(string id)
    {
        EnsureLoaded();
        return NodeValues.TryGetValue(id, out NodeEntry? e) && e.Enabled;
    }

    internal static float NodeChance(string id)
    {
        EnsureLoaded();
        return NodeValues.TryGetValue(id, out NodeEntry? e) ? e.Chance : 0f;
    }

    internal static void SetNodeEnabled(string id, bool enabled)
    {
        EnsureLoaded();
        if (!NodeValues.TryGetValue(id, out NodeEntry? e)) return;
        e.Enabled = enabled;
        Save();
        Changed?.Invoke();
    }

    internal static void SetNodeChance(string id, float chance)
    {
        EnsureLoaded();
        if (!NodeValues.TryGetValue(id, out NodeEntry? e) || !float.IsFinite(chance)) return;
        e.Chance = Math.Clamp(chance, 0f, 1f);
        Save();
        Changed?.Invoke();
    }

    internal static bool EventEnabled(string id)
    {
        EnsureLoaded();
        return EventValues.TryGetValue(id, out EventEntry? e) && e.Enabled;
    }

    internal static float EventChance(string id)
    {
        EnsureLoaded();
        return EventValues.TryGetValue(id, out EventEntry? e) ? e.Chance : 0f;
    }

    internal static void SetEventEnabled(string id, bool enabled)
    {
        EnsureLoaded();
        if (!EventValues.TryGetValue(id, out EventEntry? e)) return;
        e.Enabled = enabled;
        Save();
        Changed?.Invoke();
    }

    internal static void SetEventChance(string id, float chance)
    {
        EnsureLoaded();
        if (!EventValues.TryGetValue(id, out EventEntry? e) || !float.IsFinite(chance)) return;
        e.Chance = Math.Clamp(chance, 0f, 1f);
        Save();
        Changed?.Invoke();
    }

    private static void Save()
    {
        try
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            var model = new FileModel();
            foreach (KeyValuePair<string, NodeEntry> kv in NodeValues) model.Nodes[kv.Key] = kv.Value;
            foreach (KeyValuePair<string, EventEntry> kv in EventValues) model.Events[kv.Key] = kv.Value;
            File.WriteAllText(temp, JsonSerializer.Serialize(model));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception error) { Warn(error); }
    }

    private static void Warn(Exception error)
    {
        if (_warned) return;
        _warned = true;
        GD.PushWarning("[TonyDuty] Bridge settings unavailable: " + error.Message);
    }
}
