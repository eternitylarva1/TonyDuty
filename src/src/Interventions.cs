using System;
using System.Collections.Generic;
using System.Linq;

namespace TonyDuty;

/// <summary>主动桥段的三种形态：不问、问了给选择、问了但不遵选择。</summary>
internal enum InterventionKind
{
    Direct = 0,
    Asked = 1,
    Defiant = 2
}

/// <summary>
/// 作者干预的节奏闸门。所有主动桥段都先 TryClaim 记账，再执行。
/// 只按游戏节点触发，不用概率；每局、每幕、全局冷却三道上限。
/// 好感度不在这里改，桥段本身也不碰好感度。
/// </summary>
internal static class Interventions
{
    private sealed class Usage
    {
        internal int Run;
        internal int Act;
        internal int ActIndex;
        internal long LastMs;
    }

    private static readonly Dictionary<string, Usage> UsageById = new(StringComparer.Ordinal);
    private static long _lastAnyMs = long.MinValue / 2;

    internal static void ResetRun()
    {
        UsageById.Clear();
        _lastAnyMs = long.MinValue / 2;
    }

    /// <summary>
    /// 占一次额度并掷"是否出现"：appearanceChance 只决定这次桥段出不出现，不决定效果。
    /// 没掷中也会记一次使用，保证同一幕不会反复重掷。
    /// </summary>
    internal static bool TryClaim(string id, InterventionKind kind, int perRun, int perAct, int actIndex,
        long globalCooldownMs = 0, float appearanceChance = 1f)
    {
        long now = Environment.TickCount64;
        if (globalCooldownMs > 0 && now - _lastAnyMs < globalCooldownMs) return false;
        if (!UsageById.TryGetValue(id, out Usage? usage))
        {
            usage = new Usage { ActIndex = actIndex };
            UsageById[id] = usage;
        }
        if (usage.ActIndex != actIndex)
        {
            usage.ActIndex = actIndex;
            usage.Act = 0;
        }
        if (perRun > 0 && usage.Run >= perRun) return false;
        if (perAct > 0 && usage.Act >= perAct) return false;

        usage.Run++;
        usage.Act++;
        usage.LastMs = now;
        if (appearanceChance < 1f && Random.Shared.NextSingle() >= appearanceChance) return false;
        _lastAnyMs = now;
        return true;
    }

    internal static int RunCount(string id)
        => UsageById.TryGetValue(id, out Usage? usage) ? usage.Run : 0;
}

/// <summary>
/// 本局的「作者更新日志」：每次干预记一条，版本号递增。
/// 只记录已执行的干预，不碰好感度。
/// </summary>
internal static class AuthorPatchLog
{
    private static readonly List<string> EntriesList = new();
    private static int _shown;
    private static int _minor = -1;

    internal static void Reset()
    {
        EntriesList.Clear();
        _shown = 0;
        _minor = -1;
    }

    internal static int Count => EntriesList.Count;

    internal static int UnshownCount => EntriesList.Count - _shown;

    internal static IReadOnlyList<string> Entries => EntriesList;

    internal static string Add(string title, string detail)
    {
        _minor++;
        string version = "v0.1." + _minor;
        string line = version + " " + title + "：" + detail;
        EntriesList.Add(line);
        try { Godot.GD.Print("[TonyDuty][Patch] " + line); }
        catch { }
        return version;
    }

    /// <summary>把还没给玩家看过的条目拼成一句；取走后不再重复显示。</summary>
    internal static string TakeUnshownSummary()
    {
        if (_shown >= EntriesList.Count) return string.Empty;
        IEnumerable<string> fresh = EntriesList.Skip(_shown);
        string text = "本局更新日志：" + string.Join("；", fresh);
        _shown = EntriesList.Count;
        return text;
    }

    internal static string FullSummary()
        => EntriesList.Count == 0 ? "本局更新日志：这局我没动过东西。" : "本局更新日志：" + string.Join("；", EntriesList);

    internal static void MarkAllShown() => _shown = EntriesList.Count;
}
