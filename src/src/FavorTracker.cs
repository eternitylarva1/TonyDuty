using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace TonyDuty;

/// <summary>
/// 把清单上的每一条挂到真实事件上。
/// 只有他能"看见"的事才算数——休假期间一条都不记。
/// </summary>
internal static class FavorTracker
{
    private const string BowlbugRockId = "BOWLBUG_ROCK";

    private static CombatManager? _combat;
    private static RunManager? _run;

    // 本场战斗的封顶计数
    private static int _fullyBlocked;
    private static int _hurt;
    private static int _statusSealed;
    private static int _block16;
    private static bool _enemyOneHpWarned;

    // 跨场：连续拿牌
    private static int _pickStreak;
    private static bool _removedAny;
    private static bool _skippedAny;
    private static long _lastDeckCommentMs;

    internal static bool Roll(float chance) => Random.Shared.NextSingle() < chance;

    internal static void Install()
    {
        try
        {
            if (CombatManager.Instance is { } combat && !ReferenceEquals(combat, _combat))
            {
                if (_combat is not null) Unhook(_combat);
                _combat = combat;
                combat.CombatBegan += OnCombatBegan;
                combat.TurnStarted += OnTurnStarted;
                combat.TurnEnded += OnTurnEnded;
                combat.AboutToSwitchToEnemyTurn += OnAboutToSwitchToEnemyTurn;
                combat.CombatEnded += OnCombatEnded;
            }
            if (RunManager.Instance is { } run && !ReferenceEquals(run, _run))
            {
                if (_run is not null) _run.MapChanged -= OnMapChanged;
                _run = run;
                run.RunStarted += OnRunStarted;
                run.MapChanged += OnMapChanged;
            }
        }
        catch { } // 事件挂不上就只是没有好感度，不能影响游戏。
    }

    private static void Unhook(CombatManager combat)
    {
        combat.CombatBegan -= OnCombatBegan;
        combat.TurnStarted -= OnTurnStarted;
        combat.TurnEnded -= OnTurnEnded;
        combat.AboutToSwitchToEnemyTurn -= OnAboutToSwitchToEnemyTurn;
        combat.CombatEnded -= OnCombatEnded;
    }

    private static void OnTurnStarted(CombatState state)
    {
        try { AuthorInterventions.OnPlayerTurnStarted(state); }
        catch { }
    }

    private static void OnAboutToSwitchToEnemyTurn(CombatState state)
    {
        try { AuthorInterventions.OnAboutToSwitchToEnemyTurn(state); }
        catch { }
    }

    private static void OnRunStarted(RunState state)
    {
        FavorState.Reset();
        AuthorInterventions.ResetRun();
        _pickStreak = 0;
        _removedAny = false;
        _skippedAny = false;
    }

    /// <summary>他在地图上"翻你卡组"：卡组太薄他会嘲讽，够厚他会点头。</summary>
    private static void OnMapChanged(bool clearDrawings)
    {
        try
        {
            AuthorInterventions.OnMapChanged();
            MapNodeEvents.OnArrivedAtPoint();
            if (!DutyState.IsOnDuty) return;
            long now = Environment.TickCount64;
            if (now - _lastDeckCommentMs < 60_000) return;
            if (!Roll(0.35f)) return;
            int size = DeckSize();
            if (size <= 0) return;
            _lastDeckCommentMs = now;
            TonySprite.SayKey(size < 15 ? PetSpeech.WatchSmallDeck : PetSpeech.WatchBigDeck);
        }
        catch { }
    }

    private static int DeckSize()
    {
        try
        {
            if (RunManager.Instance?.DebugOnlyGetState() is { Players.Count: > 0 } state)
                return CardPile.GetCards(state.Players[0], PileType.Deck).Count();
        }
        catch { }
        return 0;
    }

    // ── 战斗内 ──────────────────────────────────────────────

    /// <summary>玩家回合内轻量轮询：怪物剩 1 血时给一句（每场只一次，走统一冷却）。</summary>
    internal static void PollCombatSpeech()
    {
        try
        {
            if (!DutyState.IsOnDuty) return;
            if (_enemyOneHpWarned) return;
            var combat = CombatManager.Instance;
            if (combat is null || !combat.IsInProgress || combat.IsOverOrEnding) return;
            var state = combat.DebugOnlyGetState();
            if (state is null || state.CurrentSide != CombatSide.Player) return;
            bool oneHp = state.Enemies.Any(e => e.IsAlive && e.CurrentHp == 1);
            if (!oneHp) return;
            if (SpeechDirector.SayRandom("enemy_one_hp", SpeechScenes.EnemyOneHp))
                _enemyOneHpWarned = true;
        }
        catch { }
    }

    private static void OnCombatBegan(CombatState state)
    {
        _fullyBlocked = 0;
        _hurt = 0;
        _statusSealed = 0;
        _block16 = 0;
        _enemyOneHpWarned = false;
        AuthorInterventions.OnCombatBegan();
    }

    /// <summary>1. 完全挡下。挡得越干净他越不高兴。</summary>
    internal static void OnFullyBlocked(bool fromBowlbugRock)
    {
        if (!DutyState.IsOnDuty) return;
        if (fromBowlbugRock)
        {
            // 8. 把盛碗虫的头槌整个防住，是他最不能接受的。
            FavorState.Add(-6, "bowlbug_blocked");
            AuthorInterventions.OnBowlbugFullyBlocked();
            return;
        }
        if (_fullyBlocked >= 3) return; // 同场封顶 −9
        _fullyBlocked++;
        FavorState.Add(-3, "fully_blocked");
    }

    /// <summary>2. 你掉血。他其实有点高兴，但不会一直高兴。</summary>
    internal static void OnPlayerHurt()
    {
        if (!DutyState.IsOnDuty) return;
        if (_hurt >= 3) return; // 封顶 +3
        _hurt++;
        FavorState.Add(1, "hurt");
    }

    /// <summary>8. 盛碗虫头槌实打实打中了你。</summary>
    internal static void OnBowlbugHit()
    {
        if (!DutyState.IsOnDuty) return;
        FavorState.Add(2, "bowlbug_hit");
    }

    internal static bool IsBowlbugRock(Creature? creature)
        => creature?.Monster?.Id.Entry == BowlbugRockId;

    private static void OnTurnEnded(CombatState state)
    {
        try
        {
            if (!DutyState.IsOnDuty) return;
            Player? me = LocalContext.GetMe(state);
            if (me is null) return;

            // 3. 回合结束时格挡 >= 16
            if (me.Creature.Block >= 16 && _block16 < 3)
            {
                _block16++;
                FavorState.Add(-2, "block16");
            }

            var history = CombatManager.Instance.History;
            if (history is null) return;
            List<CardPlayStartedEntry> plays = history.Entries
                .OfType<CardPlayStartedEntry>()
                .Where(e => e.HappenedThisTurn(state) && ReferenceEquals(e.CardPlay.Player, me))
                .ToList();

            foreach (CardPlayStartedEntry entry in plays)
                AuthorInterventions.ObserveCardPlayed(entry.CardPlay.Card);

            // 4. 一回合打太多张
            if (plays.Count >= 8)
            {
                int penalty = Math.Min(3 + (plays.Count - 8) / 2, 6);
                FavorState.Add(-penalty, "many_cards");
            }

            // 5. 同一张牌一回合刷三次以上
            if (plays.GroupBy(e => e.CardPlay.Card).Any(g => g.Count() >= 3))
                FavorState.Add(-3, "repeat_card");

            // 6. 一回合甩四张以上的零费牌
            if (plays.Count(e => e.CardPlay.Card.EnergyCost.Canonical == 0) >= 4)
                FavorState.Add(-2, "free_cards");

            // 7. 被塞状态牌，他喜欢这个
            int sealedNow = history.Entries
                .OfType<CardGeneratedEntry>()
                .Count(e => e.HappenedThisTurn(state) && e.Card.Type == CardType.Status);
            if (sealedNow > 0 && _statusSealed < 2)
            {
                _statusSealed++;
                FavorState.Add(1, "status_sealed");
            }

            // 偶尔才点评一句，别烦人
            FavorState.TryTurnComment(0.10f);

            // 大量叠甲：本回合结束时格挡 >= 16（每场最多触发一次同句，走统一冷却）
            if (me.Creature.Block >= 16)
            {
                SpeechDirector.SayRandom("big_block", SpeechScenes.BigBlock);
            }

            // 一回合打出 8 张以上：作者看不下去
            if (plays.Count >= 8)
            {
                SpeechDirector.SayRandom("infinite_loop", SpeechScenes.InfiniteLoop);
            }

            // 他盯着你看：本回合打出过高费牌，偶尔夸一句（走统一冷却）
            if (plays.Any(e => e.CardPlay.Card.EnergyCost.Canonical >= 3) && Roll(0.12f))
                SpeechDirector.Say("big_card", PetSpeech.WatchBigCard);
        }
        catch { }
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        try
        {
            if (!DutyState.IsOnDuty) return;
            CombatState? state = room.CombatState;
            if (state is null) return;
            Player? me = LocalContext.GetMe(state);
            if (me is null) return;

            int rounds = state.RoundNumber;

            // 9. 打得够久，他看得下去
            if (rounds >= 8) FavorState.Add(2, "long_combat");

            // 10. 结束得太快，他觉得你在偷懒
            int fast = room.RoomType switch
            {
                RoomType.Boss => 3,
                RoomType.Elite => 3,
                _ => 2
            };
            if (rounds <= fast)
            {
                int penalty = room.RoomType switch
                {
                    RoomType.Boss => -8,
                    RoomType.Elite => -3,
                    _ => -1
                };
                FavorState.Add(penalty, "fast_combat");
                // 轻松击败精英：只有真的在精英房且回合数 ≤ 3 时才说
                if (room.RoomType == RoomType.Elite)
                    SpeechDirector.SayRandom("elite_easy", SpeechScenes.EliteEasyWin);
            }

            // 11. 满血通关他不爽，残血通关他服气
            Creature creature = me.Creature;
            if (creature.MaxHp > 0)
            {
                float percent = creature.CurrentHp / (float)creature.MaxHp;
                if (percent >= 0.999f) FavorState.Add(-1, "full_hp");
                else if (percent < 0.25f)
                {
                    FavorState.Add(2, "low_hp");
                    // 濒死获胜：战斗结束时血量 < 25%
                    SpeechDirector.SayRandom("low_hp_win", SpeechScenes.LowHpWin);
                }
            }

            // 12. 拖到十五回合还在挨个磨
            if (rounds >= 15) FavorState.Add(-2, "very_long_combat");

            FavorState.TryTurnComment(0.2f);

            // 击败盛碗虫：它不在存活列表里了才说
            try
            {
                bool bowlbugDead = state.Enemies.Count > 0 &&
                                   state.Enemies.All(e => e.Monster?.Id.Entry != BowlbugRockId || !e.IsAlive);
                bool hadBowlbug = state.Enemies.Any(e => e.Monster?.Id.Entry == BowlbugRockId);
                if (hadBowlbug && bowlbugDead)
                    SpeechDirector.SayRandom("bowlbug_kill", SpeechScenes.BowlbugKill);
            }
            catch { }

            AuthorInterventions.OnCombatEnded();
        }
        catch { }
    }

    // ── 拿牌 / 跳牌 ────────────────────────────────────────

    /// <summary>13/14. 拿了牌。连着拿他才真的高兴。</summary>
    internal static void OnCardPicked()
    {
        if (!DutyState.IsOnDuty) return;
        FavorState.Add(1, "card_picked");
        _pickStreak++;
        if (_pickStreak == 3) FavorState.Add(2, "pick_streak");
        else if (_pickStreak > 3) FavorState.Add(Math.Min(_pickStreak - 3, 3), "pick_streak");
    }

    /// <summary>15. 跳牌。他最烦这个，连带把连拿的记录清掉。</summary>
    internal static void OnCardSkipped()
    {
        _pickStreak = 0;
        _skippedAny = true;
        if (!DutyState.IsOnDuty) return;
        FavorState.Add(-2, "card_skipped");
    }

    // ── 删牌 / 失去牌（滑桥同规则）────────────────────────

    /// <summary>16/17/18. 删了什么，决定他高不高兴。</summary>
    internal static void OnCardRemoved(CardModel card)
    {
        _removedAny = true;
        if (!DutyState.IsOnDuty) return;
        try
        {
            if (card.Type == CardType.Curse)
            {
                FavorState.Add(-2, "removed_curse");
                return;
            }
            string entry = card.Id.Entry;
            if (entry.Contains("STRIKE", StringComparison.OrdinalIgnoreCase)
                || entry.Contains("DEFEND", StringComparison.OrdinalIgnoreCase))
            {
                FavorState.Add(-2, "removed_basic");
                return;
            }
            // 删掉别的牌，他幸灾乐祸。
            FavorState.Add(2, "removed_other");
        }
        catch { }
    }

    /// <summary>28. 一局下来既没删牌也没跳牌。</summary>
    internal static void OnRunClean()
    {
        if (!DutyState.IsOnDuty) return;
        if (_removedAny || _skippedAny) return;
        FavorState.Add(3, "clean_run");
        TonySprite.SayKey(PetSpeech.WinClean);
    }

    /// <summary>26/27. 通关时的血量，和整局的删牌跳牌记录。</summary>
    internal static void OnRunWon()
    {
        try
        {
            if (!DutyState.IsOnDuty) return;
            if (RunManager.Instance?.DebugOnlyGetState() is not { Players.Count: > 0 } state) return;
            Creature creature = state.Players[0].Creature;
            if (creature.MaxHp > 0)
            {
                float percent = creature.CurrentHp / (float)creature.MaxHp;
                if (percent < 0.25f)
                {
                    FavorState.Add(3, "win_low_hp");
                    TonySprite.SayKey(PetSpeech.WinLowHp);
                }
                else if (percent >= 0.999f)
                {
                    FavorState.Add(-5, "win_full_hp");
                    TonySprite.SayKey(PetSpeech.WinFullHp);
                }
            }
            OnRunClean();
        }
        catch { }
    }
}

/// <summary>拿牌 / 跳牌的观察点。只读，不改任何奖励逻辑。</summary>
[HarmonyPatch(typeof(CardReward), "OnSelect")]
internal static class CardRewardPickPatch
{
    private static void Postfix(ref Task<bool> __result)
    {
        if (__result is not null) __result = After(__result);
    }

    private static async Task<bool> After(Task<bool> original)
    {
        bool complete = await original;
        try
        {
            if (complete) FavorTracker.OnCardPicked();
        }
        catch { }
        return complete;
    }
}

[HarmonyPatch(typeof(CardReward), nameof(CardReward.OnSkipped))]
internal static class CardRewardSkipPatch
{
    private static void Postfix()
    {
        try { FavorTracker.OnCardSkipped(); }
        catch { }
    }
}

/// <summary>23. 往牌组里塞诅咒——他喜欢这种"为了好处吃下去"的选择。</summary>
[HarmonyPatch(typeof(CardPileCmd), "Add",
    new[] { typeof(IEnumerable<CardModel>), typeof(CardPile), typeof(CardPilePosition),
        typeof(AbstractModel), typeof(bool), typeof(bool) })]
internal static class CurseToDeckPatch
{
    private static void Prefix(IEnumerable<CardModel> cards, CardPile newPile)
    {
        try
        {
            if (!DutyState.IsOnDuty) return;
            if (newPile.Type != PileType.Deck) return;
            if (!cards.Any(c => c.Type == CardType.Curse)) return;
            FavorState.Add(2, "curse_taken");
        }
        catch { }
    }
}

/// <summary>通关结算：残血通关他服气，满血通关他觉得你在偷懒。</summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.WinRun))]
internal static class RunWonPatch
{
    private static void Postfix(ref Task __result)
    {
        if (__result is not null) __result = After(__result);
    }

    private static async Task After(Task original)
    {
        await original;
        try { FavorTracker.OnRunWon(); }
        catch { }
    }
}

/// <summary>火堆克隆：复制附魔牌 +2。</summary>
[HarmonyPatch(typeof(CloneRestSiteOption), nameof(CloneRestSiteOption.OnSelect))]
internal static class CloneRestPatch
{
    private static void Postfix(ref Task<bool> __result)
    {
        if (__result is not null) __result = After(__result);
    }

    private static async Task<bool> After(Task<bool> original)
    {
        bool complete = await original;
        try
        {
            if (complete && DutyState.IsOnDuty) FavorState.Add(2, "rest_clone");
        }
        catch { }
        return complete;
    }
}

/// <summary>镜子复制：+1。</summary>
[HarmonyPatch(typeof(DollysMirror), nameof(DollysMirror.AfterObtained))]
internal static class DollysMirrorPatch
{
    private static void Postfix(ref Task __result)
    {
        if (__result is not null) __result = After(__result);
    }

    private static async Task After(Task original)
    {
        await original;
        try { if (DutyState.IsOnDuty) FavorState.Add(1, "mirror_copy"); }
        catch { }
    }
}
