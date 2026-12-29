using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace TonyDuty;

/// <summary>
/// 商店节点（shop_enter）的新桥段：
/// 商店四选一（帮买 / 问玩家借金币 / 主动借玩家金币 / 帮你砍价）、删牌窗口维护。
/// 借条在下一幕开始时结算（作者还钱 / 玩家还钱）。
/// </summary>
internal static class ShopEvents
{
    internal const string FourChoiceId = "shop_four";
    internal const string RemovalOfflineId = "remove_offline";

    private const string BuyKey = "buy";
    private const string BorrowKey = "borrow";
    private const string LendKey = "lend";
    private const string BargainKey = "bargain";

    internal const int BorrowFromPlayerAmount = 50; // 作者向玩家借
    internal const int LendToPlayerAmount = 50;     // 作者借给玩家
    internal const int RepayAmount = 60;            // 下一幕还 60

    private static int _authorOwesPlayer;
    private static int _playerOwesAuthor;
    private static int _debtAct = -1;
    private static bool _bargainActive;

    internal static bool BargainActive => _bargainActive;

    internal static void ResetRun()
    {
        _authorOwesPlayer = 0;
        _playerOwesAuthor = 0;
        _debtAct = -1;
        _bargainActive = false;
    }

    /// <summary>每次进商店先把上一家店的砍价作废（砍价只对当前这家店生效）。</summary>
    internal static void OnShopEntered()
    {
        _bargainActive = false;
    }

    /// <summary>按当前局面算出四选一里真正可行的选项。</summary>
    internal static List<string> AvailableChoices(MerchantInventory inventory, Player me)
    {
        List<string> options = new();
        List<MerchantEntry> stocked = StockedEntries(inventory).ToList();
        if (stocked.Count > 0) options.Add(BuyKey);
        if (me.Gold >= BorrowFromPlayerAmount) options.Add(BorrowKey);
        options.Add(LendKey);
        if (stocked.Count > 0) options.Add(BargainKey);
        return options;
    }

    internal static void DoFourChoice(MerchantInventory inventory, Player me, int actIndex)
    {
        try
        {
            List<string> options = AvailableChoices(inventory, me);
            if (options.Count == 0) return;
            string pick = options[Random.Shared.Next(options.Count)];
            switch (pick)
            {
                case BuyKey: DoBuyForYou(inventory); break;
                case BorrowKey: DoBorrowFromPlayer(me, actIndex); break;
                case LendKey: DoLendToPlayer(me, actIndex); break;
                case BargainKey: DoBargain(inventory); break;
            }
        }
        catch { }
    }

    private static IEnumerable<MerchantEntry> StockedEntries(MerchantInventory inventory)
    {
        foreach (MerchantCardEntry entry in inventory.CardEntries)
            if (entry.IsStocked) yield return entry;
        foreach (MerchantRelicEntry entry in inventory.RelicEntries)
            if (entry.IsStocked) yield return entry;
        foreach (MerchantPotionEntry entry in inventory.PotionEntries)
            if (entry.IsStocked) yield return entry;
    }

    private static string NameOf(MerchantEntry entry)
    {
        try
        {
            return entry switch
            {
                MerchantCardEntry c => c.CreationResult?.Card?.Title ?? "一张牌",
                MerchantRelicEntry r => r.Model?.Title.GetFormattedText() ?? "一件遗物",
                MerchantPotionEntry p => p.Model?.Title.GetFormattedText() ?? "一瓶药水",
                _ => "一件商品"
            };
        }
        catch { return "一件商品"; }
    }

    // ── a. 帮你买一件便宜商品（他付钱，你拿）─────────────────
    private static void DoBuyForYou(MerchantInventory inventory)
    {
        MerchantEntry? cheapest = StockedEntries(inventory).OrderBy(e => e.Cost).FirstOrDefault();
        if (cheapest is null) return;
        string name = NameOf(cheapest);
        _ = BuyForYouAsync(inventory, cheapest, name);
    }

    private static async Task BuyForYouAsync(MerchantInventory inventory, MerchantEntry entry, string name)
    {
        try
        {
            bool success = await entry.OnTryPurchaseUnsynchronized(inventory, ignoreCost: true);
            if (!success) return;
            AuthorPatchLog.Add("商店四选一", "作者买下「" + name + "」送给你，没花你的金币");
            TonySprite.SayRaw("这个我买了，算我送你的：「" + name + "」。");
            TonySprite.Fx("card");
        }
        catch { }
    }

    // ── b. 问你借金币（下一幕还，带利息）─────────────────────
    private static void DoBorrowFromPlayer(Player me, int actIndex)
    {
        try
        {
            TonySprite.AskRaw("借我 " + BorrowFromPlayerAmount + " 金？下一幕还你 " + RepayAmount + "，带利息。", accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayRaw("行，那我自己想办法。");
                        return;
                    }
                    if (me.Gold < BorrowFromPlayerAmount) return;
                    _ = PlayerCmd.LoseGold(BorrowFromPlayerAmount, me);
                    _authorOwesPlayer = RepayAmount;
                    _debtAct = actIndex;
                    AuthorPatchLog.Add("商店四选一", "向你借了 " + BorrowFromPlayerAmount + " 金，下一幕还 " + RepayAmount);
                    TonySprite.SayRaw("借我 " + BorrowFromPlayerAmount + "，下一幕还你 " + RepayAmount + "。");
                    TonySprite.Fx("gold");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    // ── c. 主动借你金币（下一幕还）──────────────────────────
    private static void DoLendToPlayer(Player me, int actIndex)
    {
        try
        {
            _ = PlayerCmd.GainGold(LendToPlayerAmount, me);
            _playerOwesAuthor = RepayAmount;
            _debtAct = actIndex;
            AuthorPatchLog.Add("商店四选一", "先借你 " + LendToPlayerAmount + " 金，下一幕你还 " + RepayAmount);
            TonySprite.SayRaw("我先借你 " + LendToPlayerAmount + " 金，下一幕还我 " + RepayAmount + "。");
            TonySprite.Fx("gold");
        }
        catch { }
    }

    // ── d. 帮你砍价（这家店全场 8 折）────────────────────────
    private static void DoBargain(MerchantInventory inventory)
    {
        try
        {
            _bargainActive = true;
            foreach (MerchantEntry entry in inventory.AllEntries) entry.OnMerchantInventoryUpdated();
            AuthorPatchLog.Add("商店四选一", "这家店的价我砍了，全场 8 折");
            TonySprite.SayRaw("这价我改一下：这家店全场 8 折。");
            TonySprite.Fx("gold");
        }
        catch { }
    }

    internal static decimal ApplyBargain(decimal price)
        => Math.Max(1m, decimal.Floor(price * 0.8m));

    // ── 删牌窗口维护：把这间店的删牌服务下线──────────────────
    internal static bool DoRemovalOffline(MerchantInventory inventory)
    {
        try
        {
            MerchantCardRemovalEntry? removal = inventory.CardRemovalEntry;
            if (removal is null || !removal.IsStocked) return false;
            removal.SetUsed();
            removal.OnMerchantInventoryUpdated();
            AuthorPatchLog.Add("删牌窗口维护", "把这家店的删牌服务下线了");
            TonySprite.SayKey(PetSpeech.RemovalOffline);
            TonySprite.Fx("remove");
            return true;
        }
        catch { return false; }
    }

    // ── 借条结算：换幕时把上一幕的借款结清──────────────────
    internal static void SettleOnActChange(int actIndex)
    {
        try
        {
            if (_debtAct < 0 || actIndex == _debtAct) return;
            _debtAct = -1;
            RunState? state = RunManager.Instance?.DebugOnlyGetState();
            if (state is not { Players.Count: > 0 }) return;
            Player me = state.Players[0];

            if (_authorOwesPlayer > 0)
            {
                int amount = _authorOwesPlayer;
                _authorOwesPlayer = 0;
                _ = PlayerCmd.GainGold(amount, me);
                AuthorPatchLog.Add("商店四选一", "还上向你借的钱 " + amount + " 金");
                TonySprite.SayRaw("上一幕借你的，还你 " + amount + " 金。");
                TonySprite.Fx("gold");
            }
            if (_playerOwesAuthor > 0)
            {
                int amount = _playerOwesAuthor;
                _playerOwesAuthor = 0;
                int take = Math.Min(amount, me.Gold);
                if (take > 0) _ = PlayerCmd.LoseGold(take, me);
                AuthorPatchLog.Add("商店四选一", "收上一幕借出的钱 " + take + " 金");
                TonySprite.SayRaw("上一幕借你的钱，该还了，扣 " + take + " 金。");
                TonySprite.Fx("gold");
            }
        }
        catch { }
    }
}

/// <summary>商店四选一的砍价：这家店所有报价打 8 折。</summary>
[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyMerchantPrice))]
internal static class ShopBargainPriceHook
{
    private static void Postfix(IRunState runState, Player player, ref decimal __result)
    {
        try
        {
            if (!ShopEvents.BargainActive) return;
            if (runState.CurrentRoom is not MerchantRoom) return;
            if (runState.Players is not { Count: > 0 } || !ReferenceEquals(player, runState.Players[0])) return;
            __result = ShopEvents.ApplyBargain(__result);
        }
        catch { }
    }
}
