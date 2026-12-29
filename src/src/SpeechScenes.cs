namespace TonyDuty;

/// <summary>
/// 场景化台词：待机（上班/休假/战斗）、回合催牌（按手牌/能量/回合）、掉血（按来源与伤害大小）。
/// 好感只改态度（更照顾 / 更刻薄），不直接念“偏爱档/失望档”。
/// </summary>
internal static class SpeechScenes
{
    // ── 待机：上班 / 休假 / 战斗 ───────────────────────────
    internal static readonly string[] IdleWork =
    {
        "idle_work_1", "idle_work_2", "idle_work_3", "idle_work_4", "idle_work_5", "idle_work_6"
    };
    internal static readonly string[] IdleOff =
    {
        "idle_off_1", "idle_off_2", "idle_off_3"
    };
    internal static readonly string[] IdleCombat =
    {
        "idle_combat_1", "idle_combat_2", "idle_combat_3", "idle_combat_4", "idle_combat_5"
    };

    // ── 待机（按好感态度）───────────────────────────────
    internal static readonly string[] IdleBlocked =
    {
        "idle_blocked_1", "idle_blocked_2", "idle_blocked_3"
    };
    internal static readonly string[] IdleDisappointed =
    {
        "idle_disappointed_1", "idle_disappointed_2", "idle_disappointed_3"
    };
    internal static readonly string[] IdleObserve =
    {
        "idle_observe_1", "idle_observe_2", "idle_observe_3"
    };
    internal static readonly string[] IdleFamiliar =
    {
        "idle_familiar_1", "idle_familiar_2", "idle_familiar_3"
    };
    internal static readonly string[] IdleFavored =
    {
        "idle_favored_1", "idle_favored_2", "idle_favored_3"
    };

    // ── 回合点评（按好感态度）───────────────────────────
    internal static readonly string[] TurnBlocked = { "turn_blocked_1", "turn_blocked_2", "turn_blocked_3" };
    internal static readonly string[] TurnDisappointed = { "turn_disappointed_1", "turn_disappointed_2", "turn_disappointed_3", "turn_disappointed_4" };
    internal static readonly string[] TurnObserve = { "turn_observe_1", "turn_observe_2", "turn_observe_3" };
    internal static readonly string[] TurnFamiliar = { "turn_familiar_1", "turn_familiar_2", "turn_familiar_3" };
    internal static readonly string[] TurnFavored = { "turn_favored_1", "turn_favored_2", "turn_favored_3" };

    // ── 催牌：按语境 ────────────────────────────────────
    /// <summary>手牌很多：催他出牌/别攒着。</summary>
    internal static readonly string[] TurnManyCards = { "turn_many_1", "turn_many_2", "turn_many_3" };
    /// <summary>手牌很少：别空过回合。</summary>
    internal static readonly string[] TurnFewCards = { "turn_few_1", "turn_few_2", "turn_few_3" };
    /// <summary>能量还多：别浪费。</summary>
    internal static readonly string[] TurnEnergyLeft = { "turn_energy_1", "turn_energy_2", "turn_energy_3" };
    /// <summary>拖到很后面的回合：作者看不下去。</summary>
    internal static readonly string[] TurnLateRound = { "turn_late_1", "turn_late_2", "turn_late_3" };

    // ── 掉血：小 / 中 / 大 与来源 ────────────────────────
    internal static readonly string[] HurtSmall = { "hurt_small_1", "hurt_small_2", "hurt_small_3" };
    internal static readonly string[] HurtMedium = { "hurt_medium_1", "hurt_medium_2", "hurt_medium_3" };
    internal static readonly string[] HurtBig = { "hurt_big_1", "hurt_big_2", "hurt_big_3" };
    internal static readonly string[] HurtSelf = { "hurt_self_1", "hurt_self_2", "hurt_self_3" };
    internal static readonly string[] HurtCrit = { "hurt_crit_1", "hurt_crit_2", "hurt_crit_3" };

    // ── 作者情境反应 ────────────────────────────────────
    internal static readonly string[] EliteEasyWin = { "elite_easy_1", "elite_easy_2" };
    internal static readonly string[] InfiniteLoop = { "infinite_loop_1", "infinite_loop_2" };
    internal static readonly string[] EnemyOneHp = { "enemy_one_hp_1", "enemy_one_hp_2" };
    internal static readonly string[] BigBlock = { "big_block_1", "big_block_2" };
    internal static readonly string[] LowHpWin = { "low_hp_win_1", "low_hp_win_2" };
    internal static readonly string[] BowlbugKill = { "bowlbug_kill_1", "bowlbug_kill_2" };
    internal static readonly string[] HugeDamage = { "huge_damage_1", "huge_damage_2" };

    /// <summary>待机：按上班/休假/战斗 + 好感档位挑一组（内容体现态度，不直说档位）。</summary>
    internal static string[] IdlePool(bool onDuty, bool inCombat, FavorTier tier)
    {
        if (!onDuty) return IdleOff;
        if (inCombat && tier == FavorTier.Observing) return IdleCombat;
        if (!inCombat && tier == FavorTier.Observing) return IdleWork;
        if (tier == FavorTier.Blocked) return IdleBlocked;
        if (tier == FavorTier.Disappointed) return IdleDisappointed;
        if (tier == FavorTier.Observing) return IdleObserve;
        if (tier == FavorTier.Familiar) return IdleFamiliar;
        return IdleFavored;
    }

    internal static string[] TurnPool(FavorTier tier) => tier switch
    {
        FavorTier.Blocked => TurnBlocked,
        FavorTier.Disappointed => TurnDisappointed,
        FavorTier.Observing => TurnObserve,
        FavorTier.Familiar => TurnFamiliar,
        _ => TurnFavored
    };

    /// <summary>催牌：按手牌数 / 能量 / 回合挑。只在战斗内由调用方触发。</summary>
    internal static string[] UrgePool(int handCount, int energy, int turnNumber)
    {
        if (turnNumber >= 8) return TurnLateRound;
        if (handCount >= 7) return TurnManyCards;
        if (handCount <= 2) return TurnFewCards;
        if (energy >= 3) return TurnEnergyLeft;
        return TurnObserve;
    }

    /// <summary>掉血：按来源与伤害大小挑（数值与语境对应）。</summary>
    internal static string[] HurtPool(bool selfInflicted, int amount, int currentHp)
    {
        if (selfInflicted) return HurtSelf;
        if (amount <= 4) return HurtSmall;
        if (amount <= 10) return HurtMedium;
        return HurtBig;
    }
}
