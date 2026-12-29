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
        [RemovalOffline] = new(RemovalOffline, "删牌按钮我下线了。卡组变薄，数据会飘。")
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
