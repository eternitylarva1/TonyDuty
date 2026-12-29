namespace TonyDuty;

/// <summary>Stable speech identifiers shared by the bubble and any future user-supplied voice pack.</summary>
public static class PetSpeech
{
    public const string Idle = "idle";
    public const string Click = "click";
    public const string Drag = "drag";
    public const string Hurt = "hurt";
    public const string FullBlock = "full_block";
    public const string CardRemoved = "card_removed";
    public const string JokeOffer = "joke_offer";
    public const string JokeDeclined = "joke_declined";
    public const string OffDutyClick = "off_duty_click";
    public const string OnDutyStart = "on_duty_start";
    public const string OffDutyStart = "off_duty_start";
    public const string FavorUp = "favor_up";
    public const string FavorUpBig = "favor_up_big";
    public const string FavorDown = "favor_down";
    public const string FavorDownBig = "favor_down_big";
    public const string TurnComment = "turn_comment";
    public const string TurnCommentLow = "turn_comment_low";
    public const string EventAsk = "event_ask";
    public const string EventPicked = "event_picked";
    public const string EventDeckQ = "event_deck_q";
    public const string EventDeckYes = "event_deck_yes";
    public const string EventMonsterQ = "event_monster_q";
    public const string EventMonsterYes = "event_monster_yes";
    public const string EventCardQ = "event_card_q";
    public const string EventCardYes = "event_card_yes";
    public const string EventNo = "event_no";
    public const string Yes = "yes";
    public const string No = "no";
    public const string WatchBigCard = "watch_big_card";
    public const string WatchSmallDeck = "watch_small_deck";
    public const string WatchBigDeck = "watch_big_deck";
    public const string WinLowHp = "win_low_hp";
    public const string WinFullHp = "win_full_hp";
    public const string WinClean = "win_clean";
    public const string BackdoorOffer = "backdoor_offer";
    public const string InfiniteAsk = "infinite_ask";
    public const string InfiniteAccepted = "infinite_accepted";
    public const string InfiniteDefiant = "infinite_defiant";
    public const string PatchApplied = "patch_applied";
    public const string PatchDeclined = "patch_declined";
    public const string TaxAccepted = "tax_accepted";
    public const string TaxAsk = "tax_ask";
    public const string Block15Said = "block15_said";
    public const string LoanAsk = "loan_ask";
    public const string LoanAccepted = "loan_accepted";
    public const string LoanDeclined = "loan_declined";
    public const string LoanRepay = "loan_repay";
    public const string TimeElderAsk = "time_elder_ask";
    public const string TimeElderAccepted = "time_elder_accepted";
    public const string TimeElderDeclined = "time_elder_declined";
    public const string TimeElderLimit = "time_elder_limit";
    public const string BowlbugBoon = "bowlbug_boon";
    public const string FindAsk = "find_ask";
    public const string FindNo = "find_no";
    public const string FindDone = "find_done";
    public const string CopyAsk = "copy_ask";
    public const string CopyAccepted = "copy_accepted";
    public const string CopyDeclined = "copy_declined";
    public const string BowlbugArmor = "bowlbug_armor";
    public const string HandSlotSaid = "hand_slot_said";
    public const string ShuffleAsk = "shuffle_ask";
    public const string ShuffleAccepted = "shuffle_accepted";
    public const string ShuffleDeclined = "shuffle_declined";
    public const string HandPatchAccepted = "hand_patch_accepted";
    public const string HandPatchDeclined = "hand_patch_declined";
    public const string Number15Said = "number15_said";
    public const string MapCouponSaid = "map_coupon_said";
    public const string MapBonfireSaid = "map_bonfire_said";
    public const string RemovalOffline = "removal_offline";

    // ── 场景化台词（按好感/上班休假/战斗 或 伤害大小 或 手牌/能量/回合 挑）──
    public const string FavorUpFamiliar = "favor_up_familiar";
    public const string FavorUpFavored = "favor_up_favored";
    public const string FavorDownDisappointed = "favor_down_disappointed";
    public const string FavorDownBlocked = "favor_down_blocked";
    public const string FavorTierBlocked = "favor_tier_blocked";
    public const string FavorTierDisappointed = "favor_tier_disappointed";
    public const string FavorTierObserving = "favor_tier_observing";
    public const string FavorTierFamiliar = "favor_tier_familiar";
    public const string FavorTierFavored = "favor_tier_favored";
    public const string DragSurprise = "drag_surprise";
    public const string DragDisdain = "drag_disdain";
    public const string LandBounce = "land_bounce";
    public const string TriplePokeFlee = "triple_poke_flee";
    public const string SprintStart = "sprint_start";

    // No voice asset has been supplied. Paths stay null until explicitly configured;
    // neither this registry nor the request event loads or plays audio.
    private static readonly Dictionary<string, PetSpeechLine> Lines = new(StringComparer.Ordinal)
    {
        [Idle] = new(Idle, "你倒是出牌啊"),
        [Click] = new(Click, "你点我干什么"),
        [Drag] = new(Drag, "放我下来"),
        [Hurt] = new(Hurt, "这也能掉血啊"),
        [FullBlock] = new(FullBlock, "又让你防住了"),
        [CardRemoved] = new(CardRemoved, "再玩小卡组我找人弄你"),
        [JokeOffer] = new(JokeOffer, "想来个鸡煲笑话吗"),
        [JokeDeclined] = new(JokeDeclined, "好吧看来你不想"),
        [OffDutyClick] = new(OffDutyClick, "别打扰我休假"),
        [OnDutyStart] = new(OnDutyStart, "上班了。让我看看你在干嘛"),
        [OffDutyStart] = new(OffDutyStart, "下班了"),
        [FavorUp] = new(FavorUp, "这局还行。"),
        [FavorUpBig] = new(FavorUpBig, "行啊，有点意思。"),
        [FavorDown] = new(FavorDown, "啧。"),
        [FavorDownBig] = new(FavorDownBig, "你是不是故意的？"),
        [TurnComment] = new(TurnComment, "你倒是快点。"),
        [TurnCommentLow] = new(TurnCommentLow, "我看着呢。"),
        [EventAsk] = new(EventAsk, "过来，问你个事。"),
        [EventPicked] = new(EventPicked, "行，就它了。"),
        [EventDeckQ] = new(EventDeckQ, "卡组给我看看"),
        [EventDeckYes] = new(EventDeckYes, "……行吧，还行。"),
        [EventMonsterQ] = new(EventMonsterQ, "有个怪看着不顺眼，削它？"),
        [EventMonsterYes] = new(EventMonsterYes, "削。"),
        [EventCardQ] = new(EventCardQ, "你那张牌有点强，要不要我调一下？"),
        [EventCardYes] = new(EventCardYes, "调了，别谢我。"),
        [EventNo] = new(EventNo, "行，那算了。"),
        [Yes] = new(Yes, "要"),
        [No] = new(No, "不要"),
        [WatchBigCard] = new(WatchBigCard, "这张还行。"),
        [WatchSmallDeck] = new(WatchSmallDeck, "就这几张？"),
        [WatchBigDeck] = new(WatchBigDeck, "这套够厚。"),
        [WinLowHp] = new(WinLowHp, "命挺硬。"),
        [WinFullHp] = new(WinFullHp, "一点血都不掉，没意思。"),
        [WinClean] = new(WinClean, "牌没删也没跳，有点东西。"),
        [BackdoorOffer] = new(BackdoorOffer, "这火堆我留了个后门：帮你免费升级了一张牌，不占这次休息。"),
        [InfiniteAsk] = new(InfiniteAsk, "你打满 8 张牌了。我帮你结束这回合，行吗？"),
        [InfiniteAccepted] = new(InfiniteAccepted, "行，回合结束。"),
        [InfiniteDefiant] = new(InfiniteDefiant, "这可由不得你。"),
        [PatchApplied] = new(PatchApplied, "改好了，下版本可别说我没动平衡。"),
        [PatchDeclined] = new(PatchDeclined, "行，那下个版本再改。"),
        [TaxAccepted] = new(TaxAccepted, "行，收下了。"),
        [TaxAsk] = new(TaxAsk, "你金币有点多，我抽 15 金当作者税。"),
        [Block15Said] = new(Block15Said, "你格挡 16，我压到 15 了。"),
        [LoanAsk] = new(LoanAsk, "借你 1 点能量，下回合开局少 1 点。借吗？"),
        [LoanAccepted] = new(LoanAccepted, "这回合能量 +1，下回合开局 -1。"),
        [LoanDeclined] = new(LoanDeclined, "行，不借。"),
        [LoanRepay] = new(LoanRepay, "上回合借的能量，现在还。"),
        [TimeElderAsk] = new(TimeElderAsk, "这回合你最多打 12 张牌，打到第 13 张我就结束你的回合。"),
        [TimeElderAccepted] = new(TimeElderAccepted, "开始计数。"),
        [TimeElderDeclined] = new(TimeElderDeclined, "行，这回不陪你玩。"),
        [TimeElderLimit] = new(TimeElderLimit, "到 12 张了，我帮你结束回合。"),
        [BowlbugBoon] = new(BowlbugBoon, "你把它挡晕了，它力量 +1，头槌伤害跟着涨。"),
        [BowlbugArmor] = new(BowlbugArmor, "我给盛碗虫（石）加了 8 点格挡。"),
        [FindAsk] = new(FindAsk, "我塞了一张随机状态牌进你的抽牌堆。你能帮我找出来吗？"),
        [FindNo] = new(FindNo, "行，那我自己找。"),
        [FindDone] = new(FindDone, "找着了？行，先放你那儿吧。"),
        [CopyAsk] = new(CopyAsk, "这张数据不错，我印一份。下个版本就收回去。"),
        [CopyAccepted] = new(CopyAccepted, "拿好，别弄丢。"),
        [CopyDeclined] = new(CopyDeclined, "不要？那下个版本也没这玩意了。"),
        [HandSlotSaid] = new(HandSlotSaid, "本场战斗手牌上限 +1（10 → 11），战斗结束还原。"),
        [ShuffleAsk] = new(ShuffleAsk, "我把抽牌堆和弃牌堆一起洗一遍，行吗？"),
        [ShuffleAccepted] = new(ShuffleAccepted, "洗好了。抽牌堆和弃牌堆都重新洗过了。"),
        [ShuffleDeclined] = new(ShuffleDeclined, "行，不洗。"),
        [HandPatchAccepted] = new(HandPatchAccepted, "这张牌本回合费用 -1。"),
        [HandPatchDeclined] = new(HandPatchDeclined, "行，按原费用打。"),
        [Number15Said] = new(Number15Said, "15？！这个数字我喜欢。"),
        [MapCouponSaid] = new(MapCouponSaid, "商店全场八折，我请的。"),
        [MapBonfireSaid] = new(MapBonfireSaid, "下一个火堆我添了把柴，回血多 5 点。"),
        [RemovalOffline] = new(RemovalOffline, "删牌按钮我下线了。卡组变薄，数据会飘。"),

        [FavorUpFamiliar] = new(FavorUpFamiliar, "熟识了，这回给你留点余地。"),
        [FavorUpFavored] = new(FavorUpFavored, "偏爱档，行，这局我多帮衬着点。"),
        [FavorDownDisappointed] = new(FavorDownDisappointed, "失望了，别指望我接下来客气。"),
        [FavorDownBlocked] = new(FavorDownBlocked, "拉黑。我记本子上了。"),
        [FavorTierBlocked] = new(FavorTierBlocked, "拉黑"),
        [FavorTierDisappointed] = new(FavorTierDisappointed, "失望"),
        [FavorTierObserving] = new(FavorTierObserving, "观察"),
        [FavorTierFamiliar] = new(FavorTierFamiliar, "熟识"),
        [FavorTierFavored] = new(FavorTierFavored, "偏爱"),
        [DragSurprise] = new(DragSurprise, "哎哎哎，放我下来！"),
        [DragDisdain] = new(DragDisdain, "拖我干嘛，这可不是拖拽测试。"),
        [LandBounce] = new(LandBounce, "咚。落地回弹，符合物理。"),
        [TriplePokeFlee] = new(TriplePokeFlee, "点三下就跑，这可由不得你。"),
        [SprintStart] = new(SprintStart, "我来改一下，马上到。"),

        // 待机（上班 / 休假 / 战斗）
        ["idle_work_1"] = new("idle_work_1", "今天这班我上得挺认真。"),
        ["idle_work_2"] = new("idle_work_2", "你出你的牌，我看着。"),
        ["idle_work_3"] = new("idle_work_3", "我写的东西，自然有点道理。"),
        ["idle_work_4"] = new("idle_work_4", "别急，这一版还没热更新。"),
        ["idle_work_5"] = new("idle_work_5", "这手牌……算了，你打吧。"),
        ["idle_work_6"] = new("idle_work_6", "我报个点：别问我点在哪。"),
        ["idle_off_1"] = new("idle_off_1", "休假呢，别看了。"),
        ["idle_off_2"] = new("idle_off_2", "今天不值班，明天再说。"),
        ["idle_off_3"] = new("idle_off_3", "我躺会儿，牌你自己看着办。"),
        ["idle_blocked_1"] = new("idle_blocked_1", "……"),
        ["idle_blocked_2"] = new("idle_blocked_2", "别跟我说话。"),
        ["idle_disappointed_1"] = new("idle_disappointed_1", "就这？"),
        ["idle_disappointed_2"] = new("idle_disappointed_2", "我暂时不想点评。"),
        ["idle_observe_1"] = new("idle_observe_1", "我在看，别演砸了。"),
        ["idle_observe_2"] = new("idle_observe_2", "嗯，先观察一下。"),
        ["idle_familiar_1"] = new("idle_familiar_1", "老熟人了，我给你留个后门。"),
        ["idle_familiar_2"] = new("idle_familiar_2", "你这打法我熟，挺稳。"),
        ["idle_favored_1"] = new("idle_favored_1", "偏爱档在这儿，随便浪。"),
        ["idle_favored_2"] = new("idle_favored_2", "这局我罩着你点。"),

        // 回合点评（按档位）
        ["turn_blocked_1"] = new("turn_blocked_1", "别看了，拉黑中。"),
        ["turn_blocked_2"] = new("turn_blocked_2", "拉黑期间，拒绝点评。"),
        ["turn_disappointed_1"] = new("turn_disappointed_1", "这回合……唉。"),
        ["turn_disappointed_2"] = new("turn_disappointed_2", "失望档，没啥好说的。"),
        ["turn_observe_1"] = new("turn_observe_1", "你倒是快点。"),
        ["turn_observe_2"] = new("turn_observe_2", "我看着呢。"),
        ["turn_familiar_1"] = new("turn_familiar_1", "熟识档，这手牌有点意思。"),
        ["turn_familiar_2"] = new("turn_familiar_2", "老熟人了，我信你一次。"),
        ["turn_favored_1"] = new("turn_favored_1", "偏爱档，随便打，出事我改。"),
        ["turn_favored_2"] = new("turn_favored_2", "这回合我给你点个赞。"),

        // 催牌（手牌 / 能量 / 回合）
        ["turn_many_1"] = new("turn_many_1", "手牌攒这么多了，出啊。"),
        ["turn_many_2"] = new("turn_many_2", "满手牌不出，留着生利息？"),
        ["turn_few_1"] = new("turn_few_1", "就两张牌，别空过回合。"),
        ["turn_few_2"] = new("turn_few_2", "手牌这么少，牌堆在笑你。"),
        ["turn_energy_1"] = new("turn_energy_1", "能量还满着，你倒是花啊。"),
        ["turn_energy_2"] = new("turn_energy_2", "留着能量下回合，它又不长腿。"),
        ["turn_late_1"] = new("turn_late_1", "都第几回合了，拖稿呢？"),
        ["turn_late_2"] = new("turn_late_2", "这回合数，我写的 boss 都嫌长。"),

        // 掉血（按来源与伤害大小）
        ["hurt_small_1"] = new("hurt_small_1", "这也能掉血啊，一点。"),
        ["hurt_small_2"] = new("hurt_small_2", "挠痒痒是吧？"),
        ["hurt_small_3"] = new("hurt_small_3", "掉了一点，账我记着。"),
        ["hurt_medium_1"] = new("hurt_medium_1", "这口血掉得挺实在。"),
        ["hurt_medium_2"] = new("hurt_medium_2", "掉血了，画面感不错。"),
        ["hurt_medium_3"] = new("hurt_medium_3", "数值挺合理，我写的。"),
        ["hurt_big_1"] = new("hurt_big_1", "这一下够狠，我都心疼了。"),
        ["hurt_big_2"] = new("hurt_big_2", "大出血，这回不是 15 的问题。"),
        ["hurt_big_3"] = new("hurt_big_3", "你还好吗，别死我面前。"),
        ["hurt_self_1"] = new("hurt_self_1", "自己掉血，那算你自愿的。"),
        ["hurt_self_2"] = new("hurt_self_2", "自伤？这设计我认可。")
    };

    public static event Action<PetSpeechLine>? VoiceRequested;

    public static PetSpeechLine GetLine(string key)
        => Lines.TryGetValue(key, out PetSpeechLine? line)
            ? line : throw new ArgumentException("Unknown pet speech key.", nameof(key));

    /// <summary>Registers a future supplied file path, without opening or playing it.</summary>
    public static void SetVoicePath(string key, string? voicePath)
    {
        PetSpeechLine line = GetLine(key);
        Lines[key] = line with { VoicePath = string.IsNullOrWhiteSpace(voicePath) ? null : voicePath };
    }

    internal static void RequestVoice(string key)
    {
        PetSpeechLine line = GetLine(key);
        if (VoiceRequested is not { } callbacks) return;
        // A future optional audio adapter must not interrupt a combat observer or
        // mouse event, and a broken listener must not suppress other listeners.
        foreach (Action<PetSpeechLine> callback in callbacks.GetInvocationList())
        {
            try { callback(line); }
            catch { }
        }
    }
}

public sealed record PetSpeechLine(string Key, string Text, string? VoicePath = null);
