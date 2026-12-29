using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace TonyDuty;

/// <summary>
/// 作者主动桥段的落地实现。节点由 TriggerPool 统一判定（节点概率 → 事件池 → 事件自身限制）。
/// 条件事件（无限修补）走 TriggerPool.TryConditional。
/// </summary>
internal static class AuthorInterventions
{
    internal const string RestBackdoorId = "rest_backdoor";
    internal const string InfinitePatchId = "infinite_patch";
    internal const string AuthorPatchId = "author_patch";
    internal const string AuthorTaxId = "author_tax";
    internal const string Block15Id = "block15";
    internal const string EnergyLoanId = "energy_loan";
    internal const string TimeElderId = "time_elder";
    internal const string BowlbugBoonId = "bowlbug_buff";
    internal const string FindItemId = "find_item";
    internal const string HandSlotId = "hand_slot";
    internal const string ShuffleDeckId = "shuffle_deck";
    internal const string HandPatchId = "hand_patch";
    internal const string AuthorPointId = "author_point";
    internal const string ShopOpenId = "shop_open";
    internal const string PotionSipId = "potion_sip";
    internal const string PotionBuyId = "potion_buy";
    internal const string Number15Id = "number15";
    internal const string RerollHandId = "reroll_hand";
    internal const string RerollIntentId = "reroll_intent";
    internal const string ReforgeId = "reforge";
    internal const string AuthorGiftId = "author_gift";
    internal const string VersionBetaId = CombatExtras.VersionBetaId;
    internal const string AuthorPlayId = CombatExtras.AuthorPlayId;
    internal const string NodeShopEnter = "shop_enter";
    internal const int HandSlotBonus = 1;
    internal static bool HandSlotBonusActive { get; private set; }
    private static bool _bowlbugArmorActive;
    private static bool _bowlbugFullyBlocked;
    private const int InfiniteThreshold = 8;
    private const int TimeElderLimitCards = 12;
    private static long _nextPollMs;
    private static readonly Dictionary<string, int> PlayedCounts = new(StringComparer.Ordinal);
    private static readonly List<string> PendingUpgrades = new();
    private static int _energyDebt;
    private static int _timeElderRound = -1;

    private const string NodeCombatStart = "combat_start";
    private const string NodeTurnStart = "turn_start";
    private const string NodeTurnEnd = "turn_end";
    private const string NodeCombatEnd = "combat_end";
    private const string NodeRestSite = "rest_site";

    internal static void ResetRun()
    {
        Interventions.ResetRun();
        TriggerPool.ResetRun();
        MapNodeEvents.ResetRun();
        ShopEvents.ResetRun();
        AuthorPatchLog.Reset();
        PlayedCounts.Clear();
        PendingUpgrades.Clear();
        CombatExtras.ResetRun();
        _energyDebt = 0;
        _timeElderRound = -1;
        HandSlotBonusActive = false;
        _bowlbugArmorActive = false;
        _bowlbugFullyBlocked = false;
        _nextPollMs = 0;
    }

    /// <summary>记录一张牌被打出过，用于「本局用得最多的牌」。</summary>
    internal static void ObserveCardPlayed(CardModel card)
    {
        try
        {
            if (card is null) return;
            string key = card.Id.Entry;
            PlayedCounts.TryGetValue(key, out int n);
            PlayedCounts[key] = n + 1;
        }
        catch { }
    }

    // ── 火堆后门（节点 rest_site）────────────────────────────
    internal static void OnRestSiteOpened()
    {
        try
        {
            if (TestMode.IsOn || !DutyState.IsOnDuty) return;
            RunState? state = RunState();
            if (state is not { Players.Count: > 0 }) return;
            if (state.CurrentActIndex != 1) return;

            CardModel? card = CardPile.GetCards(state.Players[0], PileType.Deck)
                .FirstOrDefault(c => c.IsUpgradable);
            if (card is null) return;

            if (TriggerPool.TryNode(NodeRestSite, state.CurrentActIndex) != RestBackdoorId) return;

            string cardName = card.Title;
            CardCmd.Upgrade(card, CardPreviewStyle.None);
            AuthorPatchLog.Add("火堆后门", "把「" + cardName + "」升级了");
            TonySprite.SayKey(PetSpeech.BackdoorOffer);
            TonySprite.Fx("upgrade");
        }
        catch { }
    }

    // ── 无限修补（条件事件：一回合 8 张牌）─────────────────
    internal static void PollCombat()
    {
        try
        {
            if (TestMode.IsOn) return;
            long now = System.Environment.TickCount64;
            if (now < _nextPollMs) return;
            _nextPollMs = now + 200;

            if (!DutyState.IsOnDuty) return;
            var combat = CombatManager.Instance;
            if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding || combat.IsPaused) return;
            var state = combat.DebugOnlyGetState();
            if (state is null) return;
            var me = LocalContext.GetMe(state);
            if (me is null) return;
            int actIndex = RunState()?.CurrentActIndex ?? 0;
            int round = state.RoundNumber;

            int plays;
            try
            {
                plays = combat.History.CardPlaysStarted
                    .Count(e => ReferenceEquals(e.CardPlay.Player, me) && e.HappenedThisTurn(state));
            }
            catch { return; }

            if (_timeElderRound == round && plays >= TimeElderLimitCards)
            {
                _timeElderRound = -1;
                AuthorPatchLog.Add("时间老头", "到 12 张，本回合由作者结束");
                TonySprite.SayKey(PetSpeech.TimeElderLimit);
                EndTurnDeferred();
                return;
            }

            CheckNumber15(state, me, actIndex);

            if (plays < InfiniteThreshold) return;
            if (!TriggerPool.TryConditional(InfinitePatchId, actIndex)) return;

            TonySprite.Ask(PetSpeech.InfiniteAsk, accepted =>
            {
                try
                {
                    AuthorPatchLog.Add("无限修补", "一回合打出 8 张牌，本回合由作者结束");
                    TonySprite.SayKey(accepted ? PetSpeech.InfiniteAccepted : PetSpeech.InfiniteDefiant);
                    EndTurnDeferred();
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static void EndTurnDeferred()    {
        try
        {
            Godot.Callable.From(() =>
            {
                try
                {
                    var combat = CombatManager.Instance;
                    if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding) return;
                    var state = combat.DebugOnlyGetState();
                    if (state is null) return;
                    var me = LocalContext.GetMe(state);
                    if (me?.PlayerCombatState?.Phase != PlayerTurnPhase.Play) return;
                    PlayerCmd.EndTurn(me, false);
                }
                catch { }
            }).CallDeferred();
        }
        catch { }
    }

    // ── 战斗开始（节点 combat_start 的池子）───────────────────
    internal static void OnCombatBegan()
    {
        try
        {
            if (TestMode.IsOn || !DutyState.IsOnDuty) return;
            RunState? state = RunState();
            if (state is not { Players.Count: > 0 }) return;

            _bowlbugArmorActive = false;
            _bowlbugFullyBlocked = false;
            HandSlotBonusActive = false;

            string? ev = TriggerPool.TryNode(NodeCombatStart, state.CurrentActIndex, id => id switch
            {
                BowlbugBoonId => HasBowlbug(),
                AuthorPatchId => PickPatchTarget(state.Players[0]) is not null,
                VersionBetaId => CombatExtras.CanOfferVersionBeta(state.Players[0]),
                _ => true
            });
            switch (ev)
            {
                case BowlbugBoonId: DoBowlbugArmor(); break;
                case FindItemId: DoFindItem(state.Players[0]); break;
                case HandSlotId: DoHandSlot(); break;
                case AuthorPatchId: DoAuthorPatch(state.Players[0]); break;
                case VersionBetaId: CombatExtras.DoVersionBeta(state.Players[0]); break;
            }
        }
        catch { }
    }

    private static bool HasBowlbug()
    {
        try
        {
            var combat = CombatManager.Instance;
            var st = combat?.DebugOnlyGetState();
            return st is not null && st.Enemies.Any(e => e.Monster?.Id.Entry == "BOWLBUG_ROCK");
        }
        catch { return false; }
    }

    private static void DoBowlbugArmor()
    {
        try
        {
            var combat = CombatManager.Instance;
            var combatState = combat?.DebugOnlyGetState();
            if (combatState is null) return;
            var bug = combatState.Enemies.FirstOrDefault(e => e.Monster?.Id.Entry == "BOWLBUG_ROCK");
            if (bug is null) return;

            bug.GainBlockInternal(8m);
            _bowlbugArmorActive = true;
            AuthorPatchLog.Add("护短", "盛碗虫（石）开局 +8 格挡");
            TonySprite.SayKey(PetSpeech.BowlbugArmor);
        }
        catch { }
    }

    /// <summary>盛碗虫的头槌被完全防下（会眩晕）之后，它 +1 力量。</summary>
    internal static void OnBowlbugFullyBlocked()
    {
        try
        {
            if (TestMode.IsOn) return;
            if (!_bowlbugArmorActive || _bowlbugFullyBlocked) return;
            var combat = CombatManager.Instance;
            if (combat is null) return;
            var combatState = combat.DebugOnlyGetState();
            if (combatState is null) return;
            var bug = combatState.Enemies.FirstOrDefault(e => e.Monster?.Id.Entry == "BOWLBUG_ROCK");
            if (bug is null) return;

            _bowlbugFullyBlocked = true;
            _ = PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), bug, 1m, null, null, true);
            AuthorPatchLog.Add("护短", "盛碗虫被完全防住，+1 力量");
            TonySprite.SayKey(PetSpeech.BowlbugBoon);
        }
        catch { }
    }

    private static void DoFindItem(Player me)
    {
        try
        {
            TonySprite.Ask(PetSpeech.FindAsk, accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayKey(PetSpeech.FindNo);
                        return;
                    }
                    RunState? rs = RunState();
                    if (rs is not { Players.Count: > 0 }) return;
                    var combat = CombatManager.Instance;
                    if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding) return;

                    Player owner = rs.Players[0];
                    CardModel lost = Random.Shared.Next(5) switch
                    {
                        0 => rs.CreateCard<Wound>(owner),
                        1 => rs.CreateCard<Dazed>(owner),
                        2 => rs.CreateCard<Burn>(owner),
                        3 => rs.CreateCard<Slimed>(owner),
                        _ => rs.CreateCard<MegaCrit.Sts2.Core.Models.Cards.Void>(owner)
                    };
                    _ = CardPileCmd.AddGeneratedCardsToCombat(new[] { lost }, PileType.Draw, owner);
                    AuthorPatchLog.Add("找东西", "把一张随机状态牌塞进了你的抽牌堆");
                    TonySprite.SayRaw("你抽牌堆里多了一张「" + lost.Title + "」状态牌。");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static void DoHandSlot()
    {
        try
        {
            HandSlotBonusActive = true;
            AuthorPatchLog.Add("手牌扩位", "本场战斗手牌上限 +" + HandSlotBonus);
            TonySprite.SayKey(PetSpeech.HandSlotSaid);
        }
        catch { }
    }

    private static void DoAuthorPatch(Player me)
    {
        try
        {
            CardModel? card = PickPatchTarget(me);
            if (card is null) return;

            int oldCost = card.EnergyCost.Canonical;
            string cardName = card.Title;
            string question = "「" + cardName + "」这版本有点强。费用 -1，再加个消耗，改吗？";

            TonySprite.AskRaw(question, accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayKey(PetSpeech.PatchDeclined);
                        return;
                    }
                    int newCost = Math.Max(0, oldCost - 1);
                    card.EnergyCost.SetCustomBaseCost(newCost);
                    CardCmd.ApplyKeyword(card, CardKeyword.Exhaust);
                    AuthorPatchLog.Add("作者补丁",
                        "「" + cardName + "」费用 " + oldCost + " → " + newCost + "，并加上消耗");
                    TonySprite.SayRaw("「" + cardName + "」费用 " + oldCost + " → " + newCost + "，并加上了消耗。");
                    TonySprite.Fx("upgrade");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static CardModel? PickPatchTarget(Player me)
    {
        try
        {
            CardModel? best = null;
            int bestCount = 0;
            foreach (CardModel c in CardPile.GetCards(me, PileType.Deck))
            {
                if (c.Type == CardType.Curse) continue;
                if (c.EnergyCost.Canonical < 1) continue;
                if (c.Keywords.Contains(CardKeyword.Exhaust)) continue;
                PlayedCounts.TryGetValue(c.Id.Entry, out int n);
                if (n > bestCount) { best = c; bestCount = n; }
            }
            // 至少打过两次才算「用得最多」。
            return bestCount >= 2 ? best : null;
        }
        catch { return null; }
    }

    // ── 战斗结束（节点 combat_end）─────────────────────────
    internal static void OnCombatEnded()
    {
        try
        {
            ApplyPendingUpgrades();
            if (TestMode.IsOn || !DutyState.IsOnDuty) return;
            HandSlotBonusActive = false;
            RunState? state = RunState();
            if (state is not { Players.Count: > 0 }) return;
            Player me = state.Players[0];
            if (me.Gold < 80) return;
            if (TriggerPool.TryNode(NodeCombatEnd, state.CurrentActIndex) != AuthorTaxId) return;

            const int tax = 15;
            TonySprite.Ask(PetSpeech.TaxAsk, accepted =>
            {
                try
                {
                    TonySprite.SayKey(accepted ? PetSpeech.TaxAccepted : PetSpeech.InfiniteDefiant);
                    RunState? st = RunState();
                    if (st is not { Players.Count: > 0 }) return;
                    Player target = st.Players[0];
                    if (target.Gold < tax) return;
                    _ = PlayerCmd.LoseGold(tax, target);
                    AuthorPatchLog.Add("作者抽成", "扣了 " + tax + " 金");
                    TonySprite.Fx("gold");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    // ── 玩家回合开始（节点 turn_start 的池子）────────────────
    internal static void OnPlayerTurnStarted(CombatState state)
    {
        try
        {
            if (TestMode.IsOn || !DutyState.IsOnDuty) return;
            if (state.CurrentSide != CombatSide.Player) return;
            var me = LocalContext.GetMe(state);
            if (me is null) return;

            if (_energyDebt > 0)
            {
                _energyDebt = 0;
                _ = PlayerCmd.LoseEnergy(1, me);
                TonySprite.SayKey(PetSpeech.LoanRepay);
                return;
            }

            int actIndex = RunState()?.CurrentActIndex ?? 0;
            int round = state.RoundNumber;
            bool canTimeElder = round > 1 && me.PlayerCombatState?.Phase == PlayerTurnPhase.Play;
            string? ev = TriggerPool.TryNode(NodeTurnStart, actIndex, id => id switch
            {
                ShuffleDeckId => CardPile.GetCards(me, PileType.Discard).Count()
                                  + CardPile.GetCards(me, PileType.Draw).Count() >= 3,
                HandPatchId => FindHandPatchTarget(me) is not null,
                TimeElderId => canTimeElder,
                AuthorPointId => CardPile.GetCards(me, PileType.Draw).Count() > 0,
                EnergyLoanId => me.PlayerCombatState?.Phase == PlayerTurnPhase.Play,
                AuthorPlayId => CombatExtras.IsFirstPlayableTurn(me) && CombatExtras.CanOfferAuthorPlay(me),
                RerollHandId => state.RoundNumber <= 1 && me.PlayerCombatState?.Hand.Cards.Count > 0,
                RerollIntentId => CanRerollIntent(state),
                ReforgeId => FindReforgeTarget(me) is not null,
                _ => true
            });
            switch (ev)
            {
                case EnergyLoanId: DoEnergyLoan(me); break;
                case ShuffleDeckId: DoShuffleDeck(me); break;
                case HandPatchId: DoHandPatch(me); break;
                case TimeElderId: DoTimeElder(state); break;
                case AuthorPointId: DoAuthorPoint(me); break;
                case AuthorPlayId: CombatExtras.DoAuthorPlay(me); break;
                case RerollHandId: DoRerollHand(me); break;
                case RerollIntentId: DoRerollIntent(state); break;
                case ReforgeId: DoReforge(me); break;
            }
        }
        catch { }
    }

    private static void DoEnergyLoan(Player me)
    {
        try
        {
            TonySprite.Ask(PetSpeech.LoanAsk, accepted =>
            {
                try
                {
                    if (!accepted && Random.Shared.NextSingle() >= 0.3f)
                    {
                        TonySprite.SayKey(PetSpeech.LoanDeclined);
                        return;
                    }
                    var combat = CombatManager.Instance;
                    if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding) return;
                    var st = combat.DebugOnlyGetState();
                    if (st is null) return;
                    var p = LocalContext.GetMe(st);
                    if (p is null || p.PlayerCombatState?.Phase != PlayerTurnPhase.Play) return;

                    _ = PlayerCmd.GainEnergy(1, p);
                    _energyDebt = 1;
                    AuthorPatchLog.Add("借能量", "借了 1 点能量，下回合归还");
                    TonySprite.SayRaw(accepted
                        ? "这回合能量 +1，下回合开局 -1。"
                        : "这可由不得你。");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static void DoShuffleDeck(Player me)
    {
        try
        {
            TonySprite.Ask(PetSpeech.ShuffleAsk, accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayKey(PetSpeech.ShuffleDeclined);
                        return;
                    }
                    var combat = CombatManager.Instance;
                    if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding) return;
                    _ = CardPileCmd.Shuffle(new ThrowingPlayerChoiceContext(), me);
                    AuthorPatchLog.Add("作者洗牌", "把抽牌堆和弃牌堆重新洗了");
                    TonySprite.SayKey(PetSpeech.ShuffleAccepted);
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static CardModel? FindHandPatchTarget(Player me)
    {
        try
        {
            if (me.PlayerCombatState is not { } cs) return null;
            foreach (CardModel c in cs.Hand.Cards)
            {
                if (c.Type == CardType.Curse) continue;
                if (c.EnergyCost.Canonical < 1) continue;
                return c;
            }
        }
        catch { }
        return null;
    }

    private static void DoHandPatch(Player me)
    {
        try
        {
            CardModel? target = FindHandPatchTarget(me);
            if (target is null) return;
            string cardName = target.Title;
            TonySprite.AskRaw("「" + cardName + "」这回合我改了一点：费用少 1。要吗？", accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayKey(PetSpeech.HandPatchDeclined);
                        return;
                    }
                    target.EnergyCost.AddThisTurn(-1);
                    AuthorPatchLog.Add("作者改手牌", "「" + cardName + "」本回合费用 -1");
                    TonySprite.SayRaw("「" + cardName + "」本回合费用 -1。");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static void DoTimeElder(CombatState state)
    {
        try
        {
            int askRound = state.RoundNumber;
            TonySprite.Ask(PetSpeech.TimeElderAsk, accepted =>
            {
                try
                {
                    if (!accepted && Random.Shared.NextSingle() >= 0.3f)
                    {
                        TonySprite.SayKey(PetSpeech.TimeElderDeclined);
                        return;
                    }
                    _timeElderRound = askRound;
                    TonySprite.SayKey(accepted ? PetSpeech.TimeElderAccepted : PetSpeech.InfiniteDefiant);
                    AuthorPatchLog.Add("时间老头", "本回合最多 12 张牌");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    // ── 重掷起手 / 重掷意图 / 回炉重做 ─────────────────────
    private static void DoRerollHand(Player me)
    {
        try
        {
            var hand = me.PlayerCombatState?.Hand.Cards.ToList() ?? new List<CardModel>();
            if (hand.Count == 0) return;
            int count = hand.Count;
            TonySprite.AskRaw("这手牌我看不下去，全洗回去重抽 " + count + " 张，行吗？", accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayRaw("行，就按这副手牌打。");
                        return;
                    }
                    var combat = CombatManager.Instance;
                    if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding) return;
                    _ = CardCmd.DiscardAndDraw(new ThrowingPlayerChoiceContext(), hand, count);
                    AuthorPatchLog.Add("重掷起手", "把手牌 " + count + " 张洗回并重抽");
                    TonySprite.SayRaw("重抽了 " + count + " 张。这次总该像副牌了。");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static List<MoveState> GetAlternateMoves(Creature enemy)
    {
        var list = new List<MoveState>();
        try
        {
            var machine = enemy.Monster?.MoveStateMachine;
            if (machine is null) return list;
            string current = enemy.Monster!.NextMove?.Id ?? string.Empty;
            foreach (var state in machine.States.Values.OfType<MoveState>())
            {
                if (state.Id == current || !state.CanTransitionAway) continue;
                if (state.Intents is null || state.Intents.Count == 0) continue;
                if (state.Id.Contains("DEAD", StringComparison.OrdinalIgnoreCase)
                    || state.Id.Contains("SPAWN", StringComparison.OrdinalIgnoreCase)
                    || state.Id.Contains("REATTACH", StringComparison.OrdinalIgnoreCase)
                    || state.Id.Contains("REVIV", StringComparison.OrdinalIgnoreCase))
                    continue;
                list.Add(state);
            }
        }
        catch { }
        return list;
    }

    private static bool CanRerollIntent(CombatState state)
    {
        try { return state.Enemies.Any(e => e.IsAlive && GetAlternateMoves(e).Count > 0); }
        catch { return false; }
    }

    private static void DoRerollIntent(CombatState state)
    {
        try
        {
            var candidates = state.Enemies.Where(e => e.IsAlive && GetAlternateMoves(e).Count > 0).ToList();
            if (candidates.Count == 0) return;
            TonySprite.AskRaw("这个意图不合理，我给你换一个。行吗？", accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayRaw("行，那就照着它原来的打算打。");
                        return;
                    }
                    var combat = CombatManager.Instance;
                    var fresh = combat?.DebugOnlyGetState();
                    if (fresh is null) return;
                    var pool = fresh.Enemies.Where(e => e.IsAlive && GetAlternateMoves(e).Count > 0).ToList();
                    if (pool.Count == 0) return;
                    var target = pool[Random.Shared.Next(pool.Count)];
                    var moves = GetAlternateMoves(target);
                    var chosen = moves[Random.Shared.Next(moves.Count)];
                    target.Monster!.SetMoveImmediate(chosen, true);
                    AuthorPatchLog.Add("重掷意图", "把「" + (target.Monster?.Id.Entry ?? "敌人") + "」的意图改成 " + chosen.Id);
                    TonySprite.SayRaw("给它换成了另一个意图：" + chosen.Id + "。");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static CardModel? FindReforgeTarget(Player me)
    {
        try
        {
            var hand = me.PlayerCombatState?.Hand.Cards;
            if (hand is null) return null;
            return hand.FirstOrDefault(c => c.EnergyCost.Canonical >= 2
                && !c.Keywords.Contains(CardKeyword.Exhaust));
        }
        catch { return null; }
    }

    private static void DoReforge(Player me)
    {
        try
        {
            CardModel? card = FindReforgeTarget(me);
            if (card is null) return;
            string name = card.Title;
            int cost = card.EnergyCost.Canonical;
            TonySprite.AskRaw("「" + name + "」费用 " + cost + "，有点重。我拿回去重做：这场先别用，打完给你升级版。行吗？", accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayRaw("行，旧版先留着。");
                        return;
                    }
                    var combat = CombatManager.Instance;
                    if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding) return;
                    _ = CardPileCmd.RemoveFromCombat(card);
                    finalizeReforge(card.Id.Entry, name);
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static void finalizeReforge(string cardId, string name)
    {
        try
        {
            PendingUpgrades.Add(cardId);
            AuthorPatchLog.Add("回炉重做", "「" + name + "」移出本场战斗，战后升级");
            TonySprite.SayRaw("「" + name + "」我拿回去重做了，打完这场给你升级版。");
            TonySprite.Fx("upgrade");
        }
        catch { }
    }

    private static void ApplyPendingUpgrades()
    {
        if (PendingUpgrades.Count == 0) return;
        try
        {
            RunState? state = RunState();
            if (state is not { Players.Count: > 0 }) return;
            Player me = state.Players[0];
            var deck = CardPile.GetCards(me, PileType.Deck).ToList();
            foreach (string id in PendingUpgrades)
            {
                var card = deck.FirstOrDefault(c => c.Id.Entry == id && c.IsUpgradable && c.IsMutable);
                if (card is null) continue;
                CardCmd.Upgrade(card, CardPreviewStyle.None);
                AuthorPatchLog.Add("回炉重做", "「" + card.Title + "」已升级");
            }
        }
        catch { }
        finally { PendingUpgrades.Clear(); }
    }

    // ── 玩家回合结束（节点 turn_end）───────────────────────
    internal static void OnAboutToSwitchToEnemyTurn(CombatState state)
    {
        try
        {
            if (TestMode.IsOn || !DutyState.IsOnDuty) return;
            var me = LocalContext.GetMe(state);
            if (me is null) return;
            if (me.Creature.Block < 16) return;

            int actIndex = RunState()?.CurrentActIndex ?? 0;
            if (TriggerPool.TryNode(NodeTurnEnd, actIndex) != Block15Id) return;

            int before = me.Creature.Block;
            me.Creature.LoseBlockInternal(before - 15);
            AuthorPatchLog.Add("常数 15", "格挡 " + before + " → 15");
            TonySprite.SayKey(PetSpeech.Block15Said);
        }
        catch { }
    }

    // ── 作者报点（回合开始，报抽牌堆顶）──────────────────
    private static void DoAuthorPoint(Player me)
    {
        try
        {
            CardModel? top = CardPile.GetCards(me, PileType.Draw).FirstOrDefault();
            if (top is null) return;
            AuthorPatchLog.Add("作者报点", "报出抽牌堆顶「" + top.Title + "」");
            TonySprite.SayRaw("抽牌堆顶是「" + top.Title + "」。我帮你盯着。");
        }
        catch { }
    }

    // ── 数字 15 彩蛋（条件事件）───────────────────────────
    private static void CheckNumber15(CombatState state, Player me, int actIndex)
    {
        try
        {
            bool has15 = me.Creature.Block == 15 || me.Creature.CurrentHp == 15;
            if (!has15)
            {
                foreach (var enemy in state.Enemies)
                {
                    if (enemy.CurrentHp == 15 || enemy.Block == 15) { has15 = true; break; }
                }
            }
            if (!has15) return;
            if (!TriggerPool.TryConditional(Number15Id, actIndex)) return;
            FavorState.Add(1, "number15");
            AuthorPatchLog.Add("数字 15", "看到数值 15，好感 +1");
            TonySprite.SayKey(PetSpeech.Number15Said);
            TonySprite.Fx("rare");
        }
        catch { }
    }

    // ── 商店节点（shop_enter 的池子：开张 / 尝一口 / 收购药水）──
    internal static void OnShopOpened()
    {
        try
        {
            if (TestMode.IsOn || !DutyState.IsOnDuty) return;
            RunState? run = RunState();
            if (run is not { Players.Count: > 0 }) return;
            Player me = run.Players[0];
            MerchantInventory? inventory = RunManager.Instance?.MerchantSynchronizer?.GetLocalInventory();
            if (inventory is null) return;

            ShopEvents.OnShopEntered();
            string? ev = TriggerPool.TryNode(NodeShopEnter, run.CurrentActIndex, id => id switch
            {
                ShopOpenId => inventory.CardEntries.Any(e => e.IsStocked),
                PotionSipId => me.Potions.Any(),
                PotionBuyId => me.Potions.Any(),
                ShopEvents.FourChoiceId => true,
                ShopEvents.RemovalOfflineId => inventory.CardRemovalEntry is { IsStocked: true },
                _ => true
            });
            switch (ev)
            {
                case ShopOpenId: DoShopOpen(inventory); break;
                case PotionSipId: DoPotionSip(me); break;
                case PotionBuyId: DoPotionBuy(me); break;
                case ShopEvents.FourChoiceId: ShopEvents.DoFourChoice(inventory, me, run.CurrentActIndex); break;
                case ShopEvents.RemovalOfflineId: ShopEvents.DoRemovalOffline(inventory); break;
            }
        }
        catch { }
    }

    private static void DoShopOpen(MerchantInventory inventory)
    {
        try
        {
            List<MerchantCardEntry> entries = inventory.CardEntries.Where(e => e.IsStocked).ToList();
            if (entries.Count == 0) return;
            MerchantCardEntry entry = entries[Random.Shared.Next(entries.Count)];
            entry.SetOnSale();
            entry.OnMerchantInventoryUpdated();
            string cardName = entry.CreationResult?.Card?.Title ?? "一件商品";
            int cost = entry.Cost;
            AuthorPatchLog.Add("作者开张", "「" + cardName + "」五折，现价 " + cost + " 金");
            TonySprite.SayRaw("我挑了一件打五折：「" + cardName + "」降到 " + cost + " 金。");
            TonySprite.Fx("gold");
        }
        catch { }
    }

    private static void DoPotionSip(Player me)
    {
        try
        {
            PotionModel? potion = me.Potions.FirstOrDefault();
            if (potion is null) return;
            string name = potion.Title.GetFormattedText();
            TonySprite.AskRaw("我尝一口你这瓶「" + name + "」，行吗？", accepted =>
            {
                try
                {
                    if (!accepted && Random.Shared.NextSingle() >= 0.3f)
                    {
                        TonySprite.SayRaw("行，那你自己留着喝吧。");
                        return;
                    }
                    if (!me.Potions.Contains(potion)) return;
                    _ = PotionCmd.Discard(potion);
                    _ = PlayerCmd.GainGold(10, me);
                    string reaction = PotionReaction(potion);
                    AuthorPatchLog.Add("尝一口", "喝了「" + name + "」，补回 10 金");
                    TonySprite.SayRaw((accepted ? "" : "这可由不得你。") + reaction + " 没毒，就是没了。补你 10 金。");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    private static string PotionReaction(PotionModel potion)
    {
        string id;
        try { id = potion.Id.Entry.ToUpperInvariant(); }
        catch { return "味道很怪，但没毒。"; }
        if (id.Contains("STRENGTH")) return "有点铁锈味，我喜欢。";
        if (id.Contains("BLOCK") || id.Contains("SHIELD") || id.Contains("ARMOR") || id.Contains("DEXTER"))
            return "喝下去像砌了堵墙。";
        if (id.Contains("FIRE") || id.Contains("BOMB") || id.Contains("EXPLOS") || id.Contains("POISON"))
            return "这瓶有点冲。";
        if (id.Contains("HEAL") || id.Contains("BLOOD") || id.Contains("FRUIT"))
            return "这瓶我调的，味儿对。";
        return "味道很怪，但没毒。";
    }

    private static void DoPotionBuy(Player me)
    {
        try
        {
            PotionModel? potion = me.Potions.FirstOrDefault();
            if (potion is null) return;
            int price = potion.Rarity switch
            {
                PotionRarity.Rare => 80,
                PotionRarity.Uncommon => 65,
                _ => 50
            };
            string name = potion.Title.GetFormattedText();
            TonySprite.AskRaw("你这瓶「" + name + "」我出 " + price + " 金收了，卖吗？", accepted =>
            {
                try
                {
                    if (!accepted)
                    {
                        TonySprite.SayRaw("行，你自己留着。");
                        return;
                    }
                    if (!me.Potions.Contains(potion)) return;
                    _ = PotionCmd.Discard(potion);
                    _ = PlayerCmd.GainGold(price, me);
                    AuthorPatchLog.Add("收购药水", "收了「" + name + "」，给了 " + price + " 金");
                    TonySprite.SayRaw("收了「" + name + "」，给你 " + price + " 金。");
                    TonySprite.Fx("gold");
                }
                catch { }
            }, 12f);
        }
        catch { }
    }

    // ── 更新日志播报 ───────────────────────────────────────
    internal static void OnMapChanged()
    {
        try
        {
            if (TestMode.IsOn) return;
            if (!DutyState.IsOnDuty) return;
            if (AuthorPatchLog.UnshownCount <= 0) return;
            string summary = AuthorPatchLog.TakeUnshownSummary();
            if (summary.Length > 0) TonySprite.SayRaw(summary, 8f);
        }
        catch { }
    }

    private static RunState? RunState()
    {
        try { return RunManager.Instance?.DebugOnlyGetState(); }
        catch { return null; }
    }
}

/// <summary>进火堆界面时检查作者后门。</summary>
[HarmonyLib.HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Rooms.NRestSiteRoom),
    nameof(MegaCrit.Sts2.Core.Nodes.Rooms.NRestSiteRoom._Ready))]
internal static class RestSiteBackdoorPatch
{
    private static void Postfix()
    {
        try { AuthorInterventions.OnRestSiteOpened(); }
        catch { }
    }
}

/// <summary>「手牌扩位」期间把本场手牌上限 +1，战斗结束自动还原。</summary>
[HarmonyLib.HarmonyPatch(typeof(CardPile), nameof(CardPile.MaxCardsInHand), HarmonyLib.MethodType.Getter)]
internal static class HandSlotPatch
{
    private static void Postfix(ref int __result)
    {
        try
        {
            if (AuthorInterventions.HandSlotBonusActive)
                __result += AuthorInterventions.HandSlotBonus;
        }
        catch { }
    }
}

/// <summary>进普通商店时检查「作者开张」。</summary>
[HarmonyLib.HarmonyPatch(typeof(NStandardMerchantRoom), nameof(NStandardMerchantRoom._Ready))]
internal static class StandardShopHook
{
    private static void Postfix()
    {
        try { AuthorInterventions.OnShopOpened(); }
        catch { }
    }
}

/// <summary>进 Blitz 商店时检查「作者开张」。</summary>
[HarmonyLib.HarmonyPatch(typeof(NBlitzMerchantRoom), nameof(NBlitzMerchantRoom._Ready))]
internal static class BlitzShopHook
{
    private static void Postfix()
    {
        try { AuthorInterventions.OnShopOpened(); }
        catch { }
    }
}
