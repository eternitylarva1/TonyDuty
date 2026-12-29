using System;
using System.Collections.Generic;
using System.Linq;

namespace TonyDuty;

internal enum EventRarity { Common, Rare, Epic }

/// <summary>事件的动机：帮玩家 / 整玩家 / 中性。好感只改这三类的权重，不改成功率与数值。</summary>
internal enum EventNature { Help, Mischief, Neutral }

/// <summary>
/// 时间节点 + 事件池。节点先掷「这次会不会有人来」，中了按稀有度权重从该节点的事件池抽一条。
/// 节点与事件各自有冷却与每幕/每局次数上限；全局触发后进入短冷却。
/// 条件事件（如无限修补）不走池，由 TryConditional 按自身概率判定。
/// </summary>
internal static class TriggerPool
{
    internal sealed record NodeDef(string Id, string Label, float DefaultChance, int CooldownSeconds,
        int PerActCap, int PerRunCap);

    internal sealed record EventDef(string Id, string Label, EventRarity Rarity, string[] Nodes,
        int CooldownSeconds, int PerActCap, int PerRunCap, float DefaultChance, bool Conditional = false);

    internal const long GlobalCooldownMs = 20_000;

    internal static readonly NodeDef[] Nodes =
    [
        new("combat_start", "战斗开始", 0.20f, 30, 2, 6),
        new("turn_start", "玩家回合开始", 0.12f, 45, 2, 5),
        new("turn_end", "玩家回合结束", 0.12f, 45, 2, 5),
        new("combat_end", "战斗结束", 0.20f, 30, 2, 6),
        new("map_change", "换层 / 进入新房间", 0.10f, 60, 1, 3),
        new("rest_site", "进入火堆", 0.35f, 0, 1, 2),
        new("shop_enter", "进入商店", 0.25f, 0, 1, 2),
        new("card_reward", "卡牌奖励界面", 0.20f, 0, 1, 3)
    ];

    internal static readonly EventDef[] Events =
    [
        new("bowlbug_buff", "护短", EventRarity.Common, new[] { "combat_start" }, 90, 1, 1, 0.5f),
        new("hand_slot", "手牌扩位", EventRarity.Common, new[] { "combat_start" }, 60, 1, 1, 0.3f),
        new("find_item", "找东西", EventRarity.Common, new[] { "combat_start" }, 120, 1, 1, 0.25f),
        new("author_patch", "作者补丁", EventRarity.Rare, new[] { "combat_start" }, 120, 1, 2, 0.5f),
        new("energy_loan", "借你一点能量", EventRarity.Common, new[] { "turn_start" }, 120, 1, 1, 0.4f),
        new("shuffle_deck", "作者洗牌", EventRarity.Common, new[] { "turn_start" }, 120, 1, 1, 0.3f),
        new("hand_patch", "作者改手牌", EventRarity.Common, new[] { "turn_start" }, 90, 1, 2, 0.3f),
        new("time_elder", "时间老头", EventRarity.Epic, new[] { "turn_start" }, 180, 1, 1, 0.3f),
        new("block15", "常数 15", EventRarity.Common, new[] { "turn_end" }, 90, 1, 1, 0.4f),
        new("author_tax", "作者抽成", EventRarity.Common, new[] { "combat_end" }, 120, 1, 1, 0.4f),
        new("rest_backdoor", "火堆后门", EventRarity.Rare, new[] { "rest_site" }, 0, 1, 1, 0.5f),
        new("author_point", "作者报点", EventRarity.Common, new[] { "turn_start" }, 120, 1, 1, 0.5f),
        new("shop_open", "作者开张", EventRarity.Common, new[] { "shop_enter" }, 0, 1, 1, 0.25f),
        new("potion_sip", "尝一口", EventRarity.Common, new[] { "shop_enter" }, 0, 1, 1, 0.5f),
        new("potion_buy", "收购药水", EventRarity.Common, new[] { "shop_enter" }, 0, 1, 1, 0.5f),
        new("shop_four", "商店四选一", EventRarity.Rare, new[] { "shop_enter" }, 0, 1, 1, 0.35f),
        new("remove_offline", "删牌窗口维护", EventRarity.Rare, new[] { "shop_enter" }, 0, 1, 1, 0.3f),
        new("map_discount", "作者打折券", EventRarity.Rare, new[] { "map_change" }, 0, 1, 1, 0.5f),
        new("map_bonfire", "作者添火", EventRarity.Common, new[] { "map_change" }, 0, 1, 1, 0.5f),
        new("map_guide", "作者指路", EventRarity.Common, new[] { "map_change" }, 0, 1, 2, 0.6f),
        new("card_reward_upgrade", "作者推荐", EventRarity.Common, new[] { "card_reward" }, 0, 1, 2, 0.5f),
        new("card_reward_reroll", "作者换货", EventRarity.Rare, new[] { "card_reward" }, 0, 1, 1, 0.4f),
        new("version_beta", "版本测试版", EventRarity.Rare, new[] { "combat_start" }, 120, 1, 2, 0.4f),
        new("author_play", "作者代打", EventRarity.Rare, new[] { "turn_start" }, 150, 1, 2, 0.4f),
        new("reroll_hand", "重掷起手", EventRarity.Common, new[] { "turn_start" }, 0, 1, 1, 0.25f),
        new("reroll_intent", "重掷意图", EventRarity.Rare, new[] { "turn_start" }, 90, 1, 2, 0.3f),
        new("reforge", "回炉重做", EventRarity.Rare, new[] { "turn_start" }, 90, 1, 2, 0.25f),
        new("author_gift", "作者附赠", EventRarity.Common, new[] { "card_reward" }, 0, 1, 2, 0.3f),
        new("infinite_patch", "无限修补", EventRarity.Epic, Array.Empty<string>(), 180, 1, 1, 1f, Conditional: true),
        new("number15", "数字 15", EventRarity.Common, Array.Empty<string>(), 90, 1, 2, 1f, Conditional: true),
        // 旧的二选一事件并入事件池：削个怪有真实效果，翻卡组并入作者报点/卡组点评。
        new("monster_chop", "削个怪", EventRarity.Common, new[] { "turn_start" }, 90, 1, 2, 0.3f),
        new("deck_comment", "翻卡组", EventRarity.Common, new[] { "map_change" }, 0, 1, 2, 0.3f)
    ];

    /// <summary>按事件 id 给动机分类：好感高时帮助型权重升、低时捣乱型权重升。</summary>
    internal static EventNature NatureOf(string eventId) => eventId switch
    {
        // 保护/支援玩家
        "hand_slot" or "energy_loan" or "shuffle_deck" or "hand_patch"
            or "rest_backdoor" or "author_point" or "shop_open" or "potion_buy" or "shop_four"
            or "map_discount" or "map_bonfire" or "map_guide" or "card_reward_upgrade"
            or "reroll_hand" or "reroll_intent" or "reforge" or "author_gift" or "author_play"
            or "deck_comment" => EventNature.Help,
        // 削怪：让怪更弱 = 帮玩家；「护短 / 帮敌人加甲」= 捣乱；「削个怪」不是捣乱。
        "monster_chop" => EventNature.Help,
        // 对玩家不利或纯整蛊
        "bowlbug_buff" or "find_item" or "time_elder" or "block15" or "author_tax"
            or "potion_sip" or "remove_offline" or "version_beta" or "infinite_patch"
            or "author_patch" or "number15" => EventNature.Mischief,
        // 作者补丁：降费加消耗 —— 名义上改牌、结果算「作者式平衡」，既不保证帮也不保证坑。
        _ => EventNature.Neutral
    };

    internal static double FavorWeight(string eventId)
    {
        if (!TonySettings.FavorAffectsEvents) return 1.0;
        return NatureOf(eventId) switch
        {
            EventNature.Help => FavorState.HelpWeight,
            EventNature.Mischief => FavorState.MischiefWeight,
            _ => 1.0
        };
    }

    private sealed class Usage
    {
        internal int Run;
        internal int Act;
        internal int ActIndex = -1;
        internal long LastMs = long.MinValue / 2;
    }

    private static readonly Dictionary<string, Usage> NodeUsage = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Usage> EventUsage = new(StringComparer.Ordinal);
    private static long _lastAnyMs = long.MinValue / 2;

    internal static void ResetRun()
    {
        NodeUsage.Clear();
        EventUsage.Clear();
        _lastAnyMs = long.MinValue / 2;
    }

    internal static NodeDef? Node(string id) => Nodes.FirstOrDefault(n => n.Id == id);

    internal static EventDef? Event(string id) => Events.FirstOrDefault(e => e.Id == id);

    internal static double Weight(EventRarity rarity) => rarity switch
    {
        EventRarity.Common => 60,
        EventRarity.Rare => 30,
        _ => 10
    };

    /// <summary>单个事件在抽池里的权重 = 稀有度权重 × 好感对动机的修正。</summary>
    internal static double Weight(EventDef e) => Weight(e.Rarity) * FavorWeight(e.Id);

    /// <summary>节点判定：返回本次抽中的事件 id；没有就是 null。filter 用来排除条件不满足的事件。</summary>
    internal static string? TryNode(string nodeId, int actIndex, Func<string, bool>? filter = null)
    {
        NodeDef? def = Node(nodeId);
        if (def is null) return null;
        if (!TonySettings.EventsMaster) return null;
        if (!InterventionSettings.NodeEnabled(nodeId)) return null;

        long now = Environment.TickCount64;
        if (now - _lastAnyMs < GlobalCooldownMs) return null;

        Usage nu = Get(NodeUsage, nodeId, actIndex);
        if (def.CooldownSeconds > 0 && now - nu.LastMs < def.CooldownSeconds * 1000L) return null;
        if (def.PerActCap > 0 && nu.Act >= def.PerActCap) return null;
        if (def.PerRunCap > 0 && nu.Run >= def.PerRunCap) return null;

        float chance = InterventionSettings.NodeChance(nodeId)
            * Math.Clamp(TonySettings.EventFreqPercent, 0, 100) / 100f;
        if (chance <= 0f || Random.Shared.NextSingle() >= chance) return null;

        List<EventDef> candidates = Events
            .Where(e => !e.Conditional && e.Nodes.Contains(nodeId) && Eligible(e, actIndex, now)
                        && (filter is null || filter(e.Id)))
            .ToList();
        if (candidates.Count == 0) return null;

        double total = candidates.Sum(e => Weight(e));
        double roll = Random.Shared.NextDouble() * total;
        EventDef? picked = null;
        foreach (EventDef e in candidates)
        {
            roll -= Weight(e);
            if (roll < 0) { picked = e; break; }
        }
        if (picked is null) picked = candidates[^1];

        nu.Run++;
        nu.Act++;
        nu.LastMs = now;
        Usage eu = Get(EventUsage, picked.Id, actIndex);
        eu.Run++;
        eu.Act++;
        eu.LastMs = now;
        _lastAnyMs = now;
        TonySprite.SprintToEvent();
        return picked.Id;
    }

    /// <summary>条件事件（不走节点池）：条件满足后按自身概率判定。</summary>
    internal static bool TryConditional(string eventId, int actIndex)
    {
        EventDef? def = Event(eventId);
        if (def is null) return false;
        if (!TonySettings.EventsMaster) return false;
        long now = Environment.TickCount64;
        if (now - _lastAnyMs < GlobalCooldownMs) return false;
        if (!Eligible(def, actIndex, now)) return false;

        float chance = InterventionSettings.EventChance(eventId)
            * Math.Clamp(TonySettings.EventFreqPercent, 0, 100) / 100f;
        if (chance <= 0f || Random.Shared.NextSingle() >= chance) return false;

        Usage eu = Get(EventUsage, eventId, actIndex);
        eu.Run++;
        eu.Act++;
        eu.LastMs = now;
        _lastAnyMs = now;
        TonySprite.SprintToEvent();
        return true;
    }

    private static bool Eligible(EventDef e, int actIndex, long now)
    {
        if (!InterventionSettings.EventEnabled(e.Id)) return false;
        Usage eu = Get(EventUsage, e.Id, actIndex);
        if (e.CooldownSeconds > 0 && now - eu.LastMs < e.CooldownSeconds * 1000L) return false;
        if (e.PerActCap > 0 && eu.Act >= e.PerActCap) return false;
        if (e.PerRunCap > 0 && eu.Run >= e.PerRunCap) return false;
        return true;
    }

    private static Usage Get(Dictionary<string, Usage> map, string id, int actIndex)
    {
        if (!map.TryGetValue(id, out Usage? u))
        {
            u = new Usage { ActIndex = actIndex };
            map[id] = u;
        }
        else if (u.ActIndex != actIndex)
        {
            u.ActIndex = actIndex;
            u.Act = 0;
        }
        return u;
    }

    /// <summary>调试/测试用：某事件本局已触发次数。</summary>
    internal static int RunCount(string eventId)
        => EventUsage.TryGetValue(eventId, out Usage? u) ? u.Run : 0;
}
