using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace TonyDuty;

/// <summary>
/// 卡牌奖励界面的两个桥段（节点 card_reward）：
/// 「作者推荐」三模式：帮你选（直接拿一张）、询问（升一张再问）、捣乱（指一张差的别拿）；
/// 「作者换货」把整套奖励牌重掷一遍——由不得你。
/// 节点由 TriggerPool.TryNode 统一判定；效果在 CardReward.OnSelect 开头落地，
/// 此时三张候选牌已经生成、屏幕还没建，所以升级 / 重掷的结果都能被屏幕直接画出来。
/// 拿了升级牌进组的就是升好的那张：OnSelect 里入组的就是这同一个 CardModel 实例。
/// </summary>
internal static class CardRewardEvents
{
    internal const string RewardUpgradeId = "card_reward_upgrade";
    internal const string RewardRerollId = "card_reward_reroll";
    internal const string RewardGiftId = "author_gift";
    private const string NodeCardReward = "card_reward";

    private const int ModePickForYou = 0;
    private const int ModeAsk = 1;
    private const int ModeSabotage = 2;

    private static readonly object HandledMarker = new();
    private static readonly object GiftMarker = new();

    /// <summary>「帮你选」模式等在奖励界面出现后自动按下的那张牌。</summary>
    private static CardModel? _autoPickCard;

    /// <summary>一次奖励只掷一次：奖励实例本身当 key，实例被回收后条目跟着消失，不用清理。</summary>
    private static readonly ConditionalWeakTable<CardReward, object> HandledRewards = new();
    private static readonly ConditionalWeakTable<CardReward, object> GiftRewards = new();

    internal static void OnRewardScreenOpening(CardReward reward)
    {
        try
        {
            if (reward is null || TestMode.IsOn || !DutyState.IsOnDuty) return;
            Player? me = reward.Player;
            if (me is null || !LocalContext.IsMe(me)) return;
            if (HandledRewards.TryGetValue(reward, out _)) return;
            HandledRewards.Add(reward, HandledMarker);
            _autoPickCard = null;

            List<CardModel> candidates = reward.Cards?.ToList() ?? new List<CardModel>();
            if (candidates.Count == 0) return;

            IRunState? state = me.RunState;
            int actIndex = state?.CurrentActIndex ?? 0;
            bool historyReady = state?.CurrentMapPointHistoryEntry is not null;

            string? ev = TriggerPool.TryNode(NodeCardReward, actIndex, id => id switch
            {
                RewardUpgradeId => candidates.Any(c => c is { IsMutable: true, IsUpgradable: true }),
                RewardRerollId => historyReady, // Reroll 会写地图历史，没有历史节点就不动手
                RewardGiftId => true,
                _ => true
            });
            switch (ev)
            {
                case RewardUpgradeId: DoRecommend(reward, candidates); break;
                case RewardRerollId: DoSwap(reward, candidates); break;
                case RewardGiftId:
                    GiftRewards.Add(reward, GiftMarker);
                    TonySprite.SayRaw("拿吧，拿完我再塞你一张。");
                    break;
            }
        }
        catch { } // 桥段永远不能把奖励流程弄坏。
    }

    /// <summary>「作者推荐」三模式：帮你选 / 询问 / 捣乱，各自只做一件明确的事。</summary>
    private static void DoRecommend(CardReward reward, List<CardModel> candidates)
    {
        try
        {
            if (candidates.Count == 0) return;
            int mode = Random.Shared.Next(3);
            switch (mode)
            {
                case ModePickForYou: DoPickForYou(candidates); break;
                case ModeAsk: DoAsk(candidates); break;
                default: DoSabotage(candidates); break;
            }
        }
        catch { }
    }

    /// <summary>① 帮你选：直接拿一张——界面出现后自动按下那张牌的槽位。</summary>
    private static void DoPickForYou(List<CardModel> candidates)
    {
        CardModel card = candidates[Random.Shared.Next(candidates.Count)];
        _autoPickCard = card;
        AuthorPatchLog.Add("作者推荐（帮你选）", "直接替你拿了「" + card.Title + "」");
        TonySprite.SayRaw("拿这张，我写的：「" + card.Title + "」。");
        TonySprite.Fx("card");
    }

    /// <summary>② 询问：把一张能升级的奖励先升一级，问要不要。</summary>
    private static void DoAsk(List<CardModel> candidates)
    {
        try
        {
            List<CardModel> upgradable = candidates
                .Where(c => c is { IsMutable: true, IsUpgradable: true })
                .ToList();
            if (upgradable.Count == 0) { DoSabotage(candidates); return; }
            CardModel card = upgradable[Random.Shared.Next(upgradable.Count)];
            string name = card.Title;
            try
            {
                // 直接走模型的升级通道：不走 CardCmd.Upgrade，
                // 它在战斗收尾时会因为 IsEnding 把升级整个吞掉。
                card.UpgradeInternal();
                card.FinalizeUpgradeInternal();
            }
            catch { return; } // 升不动就当无事发生，不空喊那一句
            AuthorPatchLog.Add("作者推荐（询问）", "把奖励里的「" + name + "」升了一级，问你要不要");
            TonySprite.SayRaw("「" + name + "」这张升级版我看行，要吗？");
            TonySprite.Fx("upgrade");
        }
        catch { }
    }

    /// <summary>③ 捣乱：指一张最差的，说「这张不适合你，别拿」。</summary>
    private static void DoSabotage(List<CardModel> candidates)
    {
        try
        {
            CardModel worst = candidates.OrderBy(RarityRank).First();
            AuthorPatchLog.Add("作者推荐（捣乱）", "指着「" + worst.Title + "」说这张不适合你");
            TonySprite.SayRaw("「" + worst.Title + "」这张不适合你，别拿。");
            TonySprite.Fx("rare");
        }
        catch { }
    }

    private static int RarityRank(CardModel card)
    {
        try
        {
            return card.Rarity switch
            {
                CardRarity.Rare => 4,
                CardRarity.Uncommon => 3,
                CardRarity.Common => 2,
                CardRarity.Basic => 1,
                _ => 0
            };
        }
        catch { return 0; }
    }

    /// <summary>奖励界面建好后，把「帮你选」那张牌自动按下去（等屏幕动画落位再按）。</summary>
    internal static void OnRewardScreenReady(Node screen)
    {
        try
        {
            if (screen is null) return;
            CardModel? target = _autoPickCard;
            if (target is null) return;
            _autoPickCard = null;
            _ = AutoPickAsync(screen, target);
        }
        catch { }
    }

    private static async Task AutoPickAsync(Node screen, CardModel target)
    {
        try
        {
            SceneTree? tree = screen.GetTree();
            if (tree is null) return;
            await screen.ToSignal(tree.CreateTimer(0.75), SceneTreeTimer.SignalName.Timeout);
            if (!GodotObject.IsInstanceValid(screen)) return;
            FieldInfo? rowField = AccessTools.Field(screen.GetType(), "_cardRow");
            if (rowField?.GetValue(screen) is not Control cardRow) return;
            NCardHolder? holder = null;
            foreach (Node child in cardRow.GetChildren())
            {
                if (child is NCardHolder h && ReferenceEquals(h.CardModel, target)) { holder = h; break; }
            }
            if (holder is null) return;
            MethodInfo? select = screen.GetType().GetMethod("SelectCard", BindingFlags.Instance | BindingFlags.NonPublic);
            select?.Invoke(screen, new object[] { holder });
        }
        catch { }
    }

    /// <summary>「作者换货」：整套奖励牌重掷一遍。</summary>
    private static void DoSwap(CardReward reward, List<CardModel> before)
    {
        try
        {
            bool couldReroll = reward.CanReroll;
            try { reward.Reroll(); }
            catch
            {
                RestoreCards(reward, before);
                return;
            }
            reward.CanReroll = couldReroll; // 浮木自己的重掷能力不动

            List<CardModel> after = reward.Cards?.ToList() ?? new List<CardModel>();
            if (after.Count == 0)
            {
                // 重掷出了意外也不能让奖励界面空着，把原来的牌放回去。
                RestoreCards(reward, before);
                return;
            }
            if (SameCards(before, after)) return; // 没换成就不吭声

            AuthorPatchLog.Add("作者换货", "把这次的 " + after.Count + " 张奖励牌整套重掷了");
            TonySprite.SayRaw("这三张我看着不顺眼，整套换了。你再挑。");
        }
        catch { }
    }

    private static bool SameCards(List<CardModel> before, List<CardModel> after)
    {
        if (before.Count != after.Count) return false;
        for (int i = 0; i < before.Count; i++)
        {
            if (!ReferenceEquals(before[i], after[i])) return false;
        }
        return true;
    }

    /// <summary>「作者附赠」：这次奖励真的拿了一张后，再塞一张随机牌进牌组。</summary>
    internal static async Task OnRewardTaken(CardReward reward)
    {
        try
        {
            if (reward is null || TestMode.IsOn || !DutyState.IsOnDuty) return;
            if (!GiftRewards.TryGetValue(reward, out _)) return;
            Player me = reward.Player;
            if (me is null) return;

            var options = new CardCreationOptions(
                new[] { me.Character.CardPool },
                CardCreationSource.Other,
                CardRarityOddsType.Uniform);
            CardCreationResult? created = CardFactory.CreateForReward(me, 1, options).FirstOrDefault();
            if (created is null) return;
            string name = created.Card.Title;
            await CardPileCmd.Add(created.Card, PileType.Deck);
            AuthorPatchLog.Add("作者附赠", "额外塞了一张「" + name + "」进牌组");
            TonySprite.SayRaw("拿了这些，再塞你一张「" + name + "」。");
        }
        catch { }
    }

    /// <summary>
    /// 重掷失败的兜底：把换之前的牌塞回 _cards。
    /// 只在意外路径上用，字段名要是变了也只是兜底失效，正常流程不受影响。
    /// </summary>
    private static void RestoreCards(CardReward reward, List<CardModel> cards)
    {
        try
        {
            if (AccessTools.Field(typeof(CardReward), "_cards")?.GetValue(reward)
                is List<CardCreationResult> list)
            {
                list.Clear();
                foreach (CardModel card in cards) list.Add(new CardCreationResult(card));
            }
        }
        catch { }
    }
}

/// <summary>
/// 卡牌奖励界面出现前的观察点：OnSelect 一进来、三张候选牌已生成、屏幕还没建。
/// 拿牌/跳牌的好感度记账在 FavorTracker 里，这里只管桥段。
/// </summary>
[HarmonyPatch(typeof(CardReward), "OnSelect")]
internal static class CardRewardEventsPatch
{
    private static void Prefix(CardReward __instance)
    {
        try { CardRewardEvents.OnRewardScreenOpening(__instance); }
        catch { }
    }

    private static void Postfix(CardReward __instance, ref Task<bool> __result)
    {
        if (__result is null) return;
        __result = Chain(__result, __instance);
    }

    private static async Task<bool> Chain(Task<bool> original, CardReward reward)
    {
        bool complete = await original;
        if (complete)
            await CardRewardEvents.OnRewardTaken(reward);
        return complete;
    }
}

/// <summary>奖励界面出现后，给「帮你选」模式留一个自动按牌的机会。</summary>
[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Screens.CardSelection.NCardRewardSelectionScreen), "_Ready")]
internal static class CardRewardScreenReadyHook
{
    private static void Postfix(MegaCrit.Sts2.Core.Nodes.Screens.CardSelection.NCardRewardSelectionScreen __instance)
    {
        try { CardRewardEvents.OnRewardScreenReady(__instance); }
        catch { }
    }
}
