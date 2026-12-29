using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace TonyDuty;

/// <summary>
/// map_change 节点的事件池：作者打折券 / 作者添火 / 作者指路。
/// 换层判定挂在 RunManager.EnterMapCoord 的补丁上——RunManager.MapChanged 只在新地图生成时触发，
/// 覆盖不了「走到新房间」。两边都会调 OnArrivedAtPoint，用当前地图坐标去重，同一个点只掷一次。
/// 打折券和添火是真改游戏数值的；指路是纯信息，只动嘴。
/// </summary>
internal static class MapNodeEvents
{
    internal const string MapDiscountId = "map_discount";
    internal const string MapBonfireId = "map_bonfire";
    internal const string MapGuideId = "map_guide";

    private const string NodeMapChange = "map_change";
    private const decimal DiscountRate = 0.8m; // 全场 8 折
    private const int RestHealBonus = 5;

    private static bool _discountPending;
    private static bool _discountAppliedInShop;
    private static int _restHealBonusPending;
    private static (int Act, int Col, int Row) _lastRolledPoint = (-1, int.MinValue, int.MinValue);

    internal static bool ShopDiscountActive => _discountPending;
    internal static int PendingRestHealBonus => _restHealBonusPending;

    internal static void ResetRun()
    {
        _discountPending = false;
        _discountAppliedInShop = false;
        _restHealBonusPending = 0;
        _lastRolledPoint = (-1, int.MinValue, int.MinValue);
    }

    /// <summary>换层 / 进新房间时掷一次 map_change；同一个地图点只掷一次。</summary>
    internal static void OnArrivedAtPoint()
    {
        try
        {
            // 上一家店的打折券已经用过了，走出店就作废，不带到再下一家。
            if (_discountAppliedInShop)
            {
                _discountPending = false;
                _discountAppliedInShop = false;
            }

            RunState? state = RunManager.Instance?.DebugOnlyGetState();
            if (state is not { Players.Count: > 0 }) return;
            ShopEvents.SettleOnActChange(state.CurrentActIndex);

            if (TestMode.IsOn || !DutyState.IsOnDuty) return;
            MapPoint? point = state.CurrentMapPoint;
            if (point is null) return;

            (int, int, int) key = (state.CurrentActIndex, point.coord.col, point.coord.row);
            if (key == _lastRolledPoint) return;
            _lastRolledPoint = key;

            string? ev = TriggerPool.TryNode(NodeMapChange, state.CurrentActIndex, id => id switch
            {
                // 指路要有下一层可指；添火要前面真的有火堆，别开空头支票。
                MapGuideId => point.Children.Count > 0,
                MapBonfireId => NearestAhead(point, MapPointType.RestSite, out _) is not null,
                AuthorInterventions.DeckCommentId => true,
                _ => true
            });
            switch (ev)
            {
                case MapDiscountId: DoShopCoupon(); break;
                case MapBonfireId: DoBonfire(); break;
                case MapGuideId: DoGuide(point); break;
                case AuthorInterventions.DeckCommentId: AuthorInterventions.DoDeckComment(); break;
            }
        }
        catch { } // 地图桥段只是佐料，绝不能把换层流程搞挂。
    }

    // ── 作者打折券：下一个商店全场 8 折（真改价格）──────────
    private static void DoShopCoupon()
    {
        _discountPending = true;
        _discountAppliedInShop = false;
        AuthorPatchLog.Add("作者打折券", "下一个商店全场 8 折");
        TonySprite.SayKey(PetSpeech.MapCouponSaid);
        RefreshShopPrices(); // 就站在店里发券时，让价签当场跟着变。
    }

    private static void RefreshShopPrices()
    {
        try
        {
            if (RunManager.Instance?.DebugOnlyGetState()?.CurrentRoom is not MerchantRoom) return;
            MerchantInventory? inventory = RunManager.Instance?.MerchantSynchronizer?.GetLocalInventory();
            if (inventory is null) return;
            foreach (MerchantEntry entry in inventory.AllEntries) entry.OnMerchantInventoryUpdated();
        }
        catch { }
    }

    internal static decimal ApplyShopDiscount(decimal price)
        => Math.Max(1m, decimal.Floor(price * DiscountRate));

    /// <summary>DevConsole 强制触发地图事件：打折券/添火不依赖地图点，指路需要当前地图点。</summary>
    internal static string ForceEvent(string id)
    {
        switch (id)
        {
            case MapDiscountId:
                DoShopCoupon();
                return "已触发：作者打折券";
            case MapBonfireId:
                DoBonfire();
                return "已触发：作者添火";
            case MapGuideId:
                {
                    MapPoint? point = RunManager.Instance?.DebugOnlyGetState()?.CurrentMapPoint;
                    if (point is null) return "作者指路需要当前地图点（在地图上触发）。";
                    DoGuide(point);
                    return "已触发：作者指路";
                }
            default:
                return "未知地图事件：" + id;
        }
    }

    internal static void MarkDiscountAppliedInShop() => _discountAppliedInShop = true;

    // ── 作者添火：下一个火堆回血 +5（真改数值）──────────────
    private static void DoBonfire()
    {
        _restHealBonusPending = RestHealBonus;
        AuthorPatchLog.Add("作者添火", "下一个火堆回血 +" + RestHealBonus);
        TonySprite.SayKey(PetSpeech.MapBonfireSaid);
    }

    /// <summary>火堆回血真正结算完成后把加成用掉，只对下一个火堆生效一次。</summary>
    internal static void ConsumeRestHealBonus()
    {
        if (_restHealBonusPending <= 0) return;
        _restHealBonusPending = 0;
        AuthorPatchLog.Add("作者添火", "这次火堆回血多加了 " + RestHealBonus + " 点");
    }

    // ── 作者指路：报下一层和更远处的路况（纯信息）──────────
    private static void DoGuide(MapPoint point)
    {
        string? info = DescribeAhead(point);
        if (info is null) return;
        AuthorPatchLog.Add("作者指路", info);
        TonySprite.SayRaw(info, 8f);
    }

    private static string? DescribeAhead(MapPoint point)
    {
        List<MapPoint> children = point.Children.OrderBy(c => c.coord.col).ToList();
        if (children.Count == 0) return null;

        List<string> parts = new()
        {
            "下一层有：" + string.Join("、", children.Select(TypeName)) + "。"
        };

        foreach (MapPointType target in new[] { MapPointType.RestSite, MapPointType.Shop, MapPointType.Elite })
        {
            if (NearestAhead(point, target, out int distance) is { } found)
            {
                string direction = found.coord.col < point.coord.col ? "左边"
                    : found.coord.col > point.coord.col ? "右边" : "正下方";
                parts.Add("再走 " + distance + " 层" + direction + "有" + TypeName(found) + "。");
            }
        }
        return string.Concat(parts);
    }

    /// <summary>从 from 往下找最近的目标点；距离按层数（行差）算。</summary>
    private static MapPoint? NearestAhead(MapPoint from, MapPointType type, out int distance)
    {
        distance = int.MaxValue;
        MapPoint? best = null;
        try
        {
            Queue<MapPoint> queue = new();
            HashSet<MapPoint> seen = new();
            foreach (MapPoint child in from.Children)
            {
                seen.Add(child);
                queue.Enqueue(child);
            }
            while (queue.Count > 0)
            {
                MapPoint p = queue.Dequeue();
                int d = p.coord.row - from.coord.row;
                if (p.PointType == type)
                {
                    if (d < distance) { distance = d; best = p; }
                    continue;
                }
                // 已经有更近的了，这条更深的线不用再往下看。
                if (best is not null && d >= distance) continue;
                foreach (MapPoint child in p.Children)
                    if (seen.Add(child)) queue.Enqueue(child);
            }
        }
        catch { }
        return best;
    }

    private static string TypeName(MapPoint point) => point.PointType switch
    {
        MapPointType.Shop => "商店",
        MapPointType.Treasure => "宝箱",
        MapPointType.RestSite => "火堆",
        MapPointType.Monster => "怪物",
        MapPointType.Elite => "精英",
        MapPointType.Boss => "首领",
        MapPointType.Ancient => "远古",
        MapPointType.Unknown => "未知点",
        _ => "空地"
    };
}

/// <summary>玩家在地图上走到新的地图点：在这里掷 map_change 事件。</summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterMapCoord))]
internal static class MapTravelHook
{
    private static void Postfix(ref Task __result)
    {
        if (__result is null) return;
        __result = After(__result);
    }

    private static async Task After(Task original)
    {
        // 原任务的异常照原样传回去，别吞。
        await original;
        try { MapNodeEvents.OnArrivedAtPoint(); }
        catch { }
    }
}

/// <summary>打折券生效：商店里每笔报价都过一遍作者的手，全场 8 折。</summary>
[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyMerchantPrice))]
internal static class ShopDiscountPriceHook
{
    private static void Postfix(IRunState runState, Player player, ref decimal __result)
    {
        try
        {
            if (!MapNodeEvents.ShopDiscountActive) return;
            if (runState.CurrentRoom is not MerchantRoom) return;
            if (runState.Players is not { Count: > 0 } || !ReferenceEquals(player, runState.Players[0])) return;
            __result = MapNodeEvents.ApplyShopDiscount(__result);
            MapNodeEvents.MarkDiscountAppliedInShop();
        }
        catch { }
    }
}

/// <summary>添火生效：火堆回血 +5。结算入口只有一个，改这里最稳。</summary>
[HarmonyPatch(typeof(HealRestSiteOption), nameof(HealRestSiteOption.GetHealAmount))]
internal static class BonfireHealHook
{
    private static void Postfix(ref decimal __result)
    {
        try
        {
            int bonus = MapNodeEvents.PendingRestHealBonus;
            if (bonus > 0) __result += bonus;
        }
        catch { }
    }
}

/// <summary>回血结算完成后把添火用掉，只生效一次。</summary>
[HarmonyPatch(typeof(HealRestSiteOption), nameof(HealRestSiteOption.ExecuteRestSiteHeal))]
internal static class BonfireHealConsumeHook
{
    private static void Postfix(ref Task __result)
    {
        if (__result is null) return;
        __result = After(__result);
    }

    private static async Task After(Task original)
    {
        await original;
        try { MapNodeEvents.ConsumeRestHealBonus(); }
        catch { }
    }
}
