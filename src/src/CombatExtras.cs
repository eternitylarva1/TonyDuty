using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace TonyDuty;

/// <summary>
/// 战斗向的额外作者桥段。两个事件：
/// 1) 版本测试版（combat_start）——从牌组挑一张可升级未升级的牌，答应就升级但费用 +1（永久，本局有效）。
/// 2) 作者代打（turn_start，仅玩家本场第一回合）——作者花你的能量替你打一张手上的攻击牌。
/// 台词规则：问句先讲清效果与代价；直接动手的那种才在事后说明效果。
/// </summary>
internal static class CombatExtras
{
    internal const string VersionBetaId = "version_beta";
    internal const string AuthorPlayId = "author_play";

    /// <summary>版本测试版的代价：升级之后费用加多少。</summary>
    private const int BetaCostPenalty = 1;

    /// <summary>问句气泡停多久（超时算「否」）。</summary>
    private const int AskSeconds = 14;

    internal static void ResetRun()
    {
        // 目前没有跨局状态，保留入口以便后续加限制。
    }

    // ── 版本测试版（节点 combat_start）────────────────────────

    internal static bool CanOfferVersionBeta(Player me) => PickBetaTarget(me) is not null;

    /// <summary>挑一张能上「测试版」的牌：可升级、未升级、非诅咒、非 X 费、费用可读。</summary>
    private static CardModel? PickBetaTarget(Player me)
    {
        try
        {
            List<CardModel> candidates = new();
            foreach (CardModel card in CardPile.GetCards(me, PileType.Deck))
            {
                if (IsBetaTarget(card)) candidates.Add(card);
            }
            if (candidates.Count == 0) return null;
            return candidates[Random.Shared.Next(candidates.Count)];
        }
        catch { return null; }
    }

    private static bool IsBetaTarget(CardModel card)
    {
        try
        {
            if (!card.IsUpgradable || card.IsUpgraded) return false;
            if (!card.IsMutable) return false; // 改不了的原型牌直接跳过，别出现升了级没加费
            if (card.Type == CardType.Curse) return false;
            if (card.EnergyCost.CostsX) return false;
            if (card.Keywords.Contains(CardKeyword.Unplayable)) return false;
            // 负费用是「不可打出」的特殊显示，加费用没有意义。
            return card.EnergyCost.GetWithModifiers(CostModifiers.None) >= 0;
        }
        catch { return false; }
    }

    internal static void DoVersionBeta(Player me)
    {
        try
        {
            CardModel? card = PickBetaTarget(me);
            if (card is null) return;
            string cardName = card.Title;
            string question = "「" + cardName + "」我想把测试版放进来：现在就升级，但费用 +"
                              + BetaCostPenalty + "，这局之后都是这个价。试吗？";

            TonySprite.AskRaw(question, accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayRaw("行，那就先不试。正式版照旧。");
                        return;
                    }
                    if (!IsBetaTarget(card)) return;

                    CardCmd.Upgrade(card, CardPreviewStyle.None);
                    int after = card.EnergyCost.GetWithModifiers(CostModifiers.None);
                    int final = after + BetaCostPenalty;
                    card.EnergyCost.SetCustomBaseCost(final);

                    AuthorPatchLog.Add("版本测试版",
                        "「" + cardName + "」升级，费用 " + after + " → " + final + "（测试版）");
                    TonySprite.SayRaw("「" + cardName + "」上测试版了：升级生效，费用 "
                                      + after + " → " + final + "。测出问题别说我没提醒。");
                }
                catch { }
            }, AskSeconds);
        }
        catch { }
    }

    // ── 作者代打（节点 turn_start，仅本场第一回合）──────────────

    /// <summary>是不是玩家在这场的第一个回合，且已经进入可以出牌的阶段。</summary>
    internal static bool IsFirstPlayableTurn(Player me)
    {
        try
        {
            if (me.PlayerCombatState is not { } cs) return false;
            if (cs.TurnNumber != 1) return false;
            return cs.Phase == PlayerTurnPhase.Play;
        }
        catch { return false; }
    }

    internal static bool CanOfferAuthorPlay(Player me) => PickPlayTarget(me) is not null;

    /// <summary>挑一张作者能替你打出的牌：攻击牌、非 X 费、够能量、当前真的能打。
    /// 只碰攻击牌：攻击牌几乎不会在结算途中等玩家点选，用 ThrowingPlayerChoiceContext 最安全。</summary>
    private static CardModel? PickPlayTarget(Player me)
    {
        try
        {
            if (me.PlayerCombatState is not { } cs) return null;
            List<CardModel> candidates = new();
            foreach (CardModel card in cs.Hand.Cards)
            {
                if (card.Type != CardType.Attack) continue;
                if (card.EnergyCost.CostsX) continue;
                if (!card.CanPlay()) continue;
                int cost = card.EnergyCost.GetAmountToSpend();
                if (cost < 1) continue;          // 0 费不算「花你的能量」
                if (cost > cs.Energy) continue;  // 能量不够就不打
                candidates.Add(card);
            }
            if (candidates.Count == 0) return null;
            return candidates[Random.Shared.Next(candidates.Count)];
        }
        catch { return null; }
    }

    internal static void DoAuthorPlay(Player me)
    {
        try
        {
            CardModel? card = PickPlayTarget(me);
            if (card is null) return;

            string cardName = card.Title;
            int cost = card.EnergyCost.GetAmountToSpend();
            string question = "这回合我先替你打一张「" + cardName + "」，花你 " + cost + " 点能量，不用你点。打吗？";

            TonySprite.AskRaw(question, accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayRaw("行，那你自己打。");
                        return;
                    }
                    TaskHelper.RunSafely(PlayForYou(card, cardName));
                }
                catch { }
            }, AskSeconds);
        }
        catch { }
    }

    /// <summary>
    /// 真正替玩家打牌。全程 try/catch：任何一步失败都只写日志 + 说一句，不把异常带进战斗。
    /// 用 ThrowingPlayerChoiceContext —— 万一这张牌在结算途中等玩家点选就会抛，由 catch 兜住。
    /// </summary>
    private static async Task PlayForYou(CardModel card, string cardName)
    {
        bool energySpent = false;
        try
        {
            CombatManager? combat = CombatManager.Instance;
            if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding || combat.IsPaused) return;
            CombatState? state = combat.DebugOnlyGetState();
            if (state is null) return;

            Player? p = LocalContext.GetMe(state);
            if (p is null || p.Creature.IsDead) return;
            if (p.PlayerCombatState is not { } cs) return;
            if (cs.Phase != PlayerTurnPhase.Play) return;      // 玩家已经结束回合或进入别的阶段
            if (!cs.Hand.Cards.Contains(card)) return;         // 牌已经不在手上了
            if (!card.CanPlay()) return;

            int cost = card.EnergyCost.GetAmountToSpend();
            if (cost < 0 || cost > cs.Energy) return;

            Creature? target = null;
            if (card.TargetType == TargetType.AnyEnemy)
            {
                IReadOnlyList<Creature> hittable = state.HittableEnemies;
                if (hittable.Count == 0) return;
                target = hittable[Random.Shared.Next(hittable.Count)];
            }
            else if (card.TargetType == TargetType.AnyAlly || card.TargetType == TargetType.AnyPlayer)
            {
                return; // 需要点选的队友目标：交给玩家自己
            }

            await PlayerCmd.LoseEnergy(cost, p);
            energySpent = true;
            await CardCmd.AutoPlay(new ThrowingPlayerChoiceContext(), card, target, AutoPlayType.Default);

            AuthorPatchLog.Add("作者代打", "替你打出「" + cardName + "」，花了 " + cost + " 点能量");
            TonySprite.SayRaw("「" + cardName + "」我替你打了，能量 -" + cost + "。");
        }
        catch (Exception error)
        {
            try { Godot.GD.PushWarning("[TonyDuty] 作者代打失败：" + error.GetType().Name + " " + error.Message); }
            catch { }
            try { Recover(card, energySpent); } catch { }
            try { TonySprite.SayRaw("「" + cardName + "」我没打出去，当我没动手。"); }
            catch { }
        }
    }

    /// <summary>打牌途中抛异常时尽量把牌塞回手牌，别让它卡在出牌堆里。</summary>
    private static void Recover(CardModel card, bool energySpent)
    {
        if (!energySpent) return;
        try
        {
            if (card.Pile?.Type == PileType.Play)
                TaskHelper.RunSafely(CardPileCmd.Add(card, PileType.Hand, CardPilePosition.Top, null, skipVisuals: true));
        }
        catch { }
    }
}
