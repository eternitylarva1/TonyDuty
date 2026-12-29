namespace TonyDuty;

/// <summary>
/// 台词引擎：频率缩放（TonySettings.SpeechPercent）、同类冷却（20–30 秒）、防连续重复、去重。
/// 所有"他主动说话"的入口都经过这里；事件里的强制台词（说了什么就该显示什么）走 SayKey / SayRaw 直通。
/// 冷却用真实时间（Environment.TickCount64），与游戏内暂停无关。
/// </summary>
internal static class SpeechDirector
{
    private const long CategoryCooldownMs = 22_000;
    private const long KeyCooldownMs = 25_000;

    private static readonly Dictionary<string, long> LastByCategory = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, long> LastByKey = new(StringComparer.Ordinal);
    private static string _lastKey = string.Empty;

    internal static long LastAt(string key) => LastByKey.TryGetValue(key, out long t) ? t : 0;

    internal static bool Allowed(string category, string key, out string? reason)
    {
        reason = null;
        long now = Environment.TickCount64;
        if (!string.IsNullOrEmpty(key) && key == _lastKey) { reason = "repeat"; return false; }
        if (LastByCategory.TryGetValue(category, out long ct) && now - ct < CategoryCooldownMs)
        {
            reason = "category";
            return false;
        }
        if (LastByKey.TryGetValue(key, out long kt) && now - kt < KeyCooldownMs)
        {
            reason = "key";
            return false;
        }
        return true;
    }

    internal static void Mark(string category, string key)
    {
        long now = Environment.TickCount64;
        LastByCategory[category] = now;
        LastByKey[key] = now;
        _lastKey = key;
    }

    /// <summary>随机抽一句：先按类别冷却粗筛，再逐个检查候选的完整冷却（同句冷却/上一句），只从可通过的候选里抽。</summary>
    internal static bool SayRandom(string category, IReadOnlyList<string> keys)
    {
        if (keys.Count == 0) return false;
        if (Random.Shared.Next(100) >= TonySettings.SpeechPercent) return false;

        long now = Environment.TickCount64;
        if (LastByCategory.TryGetValue(category, out long ct) && now - ct < CategoryCooldownMs) return false;

        var allowed = new List<string>();
        foreach (var key in keys)
        {
            if (string.IsNullOrEmpty(key)) continue;
            if (key == _lastKey) continue;
            if (LastByKey.TryGetValue(key, out long kt) && now - kt < KeyCooldownMs) continue;
            if (!allowed.Contains(key)) allowed.Add(key);
        }
        if (allowed.Count == 0) return false;

        string picked = allowed[Random.Shared.Next(allowed.Count)];
        Mark(category, picked);
        TonySprite.SayKey(picked);
        return true;
    }

    internal static bool Say(string category, string key)
    {
        if (Random.Shared.Next(100) >= TonySettings.SpeechPercent) return false;
        if (!Allowed(category, key, out _)) return false;
        Mark(category, key);
        TonySprite.SayKey(key);
        return true;
    }
}
