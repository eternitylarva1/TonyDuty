namespace TonyDuty;

internal enum FavorTier { Blocked, Disappointed, Observing, Familiar, Favored }

/// <summary>
/// 好感度：0 到 100，起手 50，每局重置。
/// 它不直接改战斗数值：只改他愿意怎么帮你/怎么整你、以及用什么语气。
/// 五档：拉黑 ≤19 / 失望 20–39 / 观察 40–59 / 熟识 60–79 / 偏爱 ≥80。
/// </summary>
internal static class FavorState
{
    private const int Min = 0;
    private const int Max = 100;
    private const int Start = 50;

    // 攒够这么多幅度才值得开口，不然他每掉一滴血都要说话。
    private const float CommentThreshold = 6f;
    private const long CommentCooldownMs = 22000;

    private static float _value = Start;
    private static float _pending;
    private static long _lastCommentMs;

    internal static int Value => Math.Clamp((int)MathF.Round(_value), Min, Max);

    internal static FavorTier Tier => TierOf(Value);

    internal static FavorTier TierOf(int value) => value switch
    {
        <= 19 => FavorTier.Blocked,
        <= 39 => FavorTier.Disappointed,
        <= 59 => FavorTier.Observing,
        <= 79 => FavorTier.Familiar,
        _ => FavorTier.Favored
    };

    internal static string TierName => Tier switch
    {
        FavorTier.Blocked => "拉黑",
        FavorTier.Disappointed => "失望",
        FavorTier.Observing => "观察",
        FavorTier.Familiar => "熟识",
        _ => "偏爱"
    };

    internal static string TierNameOf(FavorTier tier) => tier switch
    {
        FavorTier.Blocked => "拉黑",
        FavorTier.Disappointed => "失望",
        FavorTier.Observing => "观察",
        FavorTier.Familiar => "熟识",
        _ => "偏爱"
    };

    /// <summary>事件选择偏好：高好感更愿意帮，低好感更愿意捣乱（只改权重，不改成功率与数值）。</summary>
    internal static double HelpWeight => Tier switch
    {
        FavorTier.Blocked => 0.35,
        FavorTier.Disappointed => 0.6,
        FavorTier.Observing => 1.0,
        FavorTier.Familiar => 1.5,
        _ => 2.2
    };

    internal static double MischiefWeight => Tier switch
    {
        FavorTier.Blocked => 3.0,
        FavorTier.Disappointed => 1.8,
        FavorTier.Observing => 1.0,
        FavorTier.Familiar => 0.7,
        _ => 0.4
    };

    /// <summary>每局开头都回到 50。</summary>
    internal static void Reset()
    {
        _value = Start;
        _pending = 0;
        _lastCommentMs = 0;
    }

    /// <summary>DevConsole 用：直接设定好感值（0–100）。</summary>
    internal static void SetValue(int value)
    {
        _value = Math.Clamp(value, Min, Max);
        _pending = 0;
        Godot.GD.Print($"[TonyDuty] favor set to {Value} ({TierName})");
    }

    /// <summary>加减好感度；攒够幅度、且他正好在上班，才开口说一句。</summary>
    internal static void Add(int delta, string reason)
    {
        if (delta == 0) return;
        _value = Math.Clamp(_value + delta, Min, Max);
        _pending += delta;
        // 留一行日志，方便事后核对是哪个事件在改数字。
        Godot.GD.Print($"[TonyDuty] favor {Value} ({delta:+0;-0}) {reason}");
        if (MathF.Abs(_pending) < CommentThreshold) return;
        if (!DutyState.IsOnDuty) return;
        long now = Environment.TickCount64;
        if (now - _lastCommentMs < CommentCooldownMs) return;
        _lastCommentMs = now;
        bool big = MathF.Abs(_pending) >= CommentThreshold * 2f;
        int pendingSign = _pending > 0 ? 1 : (_pending < 0 ? -1 : 0);
        _pending = 0;
        // 按档位挑语气：关系越好越热情，越差越冷。方向看这一次的变化，不看当前好感。
        int tier = (int)Tier;
        string key;
        if (pendingSign > 0)
            key = big ? (tier >= 2 ? PetSpeech.FavorUpBig : PetSpeech.FavorUp)
                      : tier >= 4 ? PetSpeech.FavorUpFavored : tier >= 3 ? PetSpeech.FavorUpFamiliar : PetSpeech.FavorUp;
        else
            key = big ? (tier <= 1 ? PetSpeech.FavorDownBig : PetSpeech.FavorDown)
                      : tier <= 0 ? PetSpeech.FavorDownBlocked : tier <= 1 ? PetSpeech.FavorDownDisappointed : PetSpeech.FavorDown;
        TonySprite.SayKey(key);
    }

    /// <summary>回合结束时的随口一句，纯装饰，不改数值。按档位 + 手牌/能量/回合挑。</summary>
    internal static void TryTurnComment(float chance)
    {
        if (!DutyState.IsOnDuty) return;
        if (Random.Shared.NextSingle() >= chance) return;
        string[] pool = SpeechScenes.TurnPool(Tier);
        try
        {
            var combat = MegaCrit.Sts2.Core.Combat.CombatManager.Instance;
            var state = combat?.DebugOnlyGetState();
            var me = state is null ? null : MegaCrit.Sts2.Core.Context.LocalContext.GetMe(state);
            if (me?.PlayerCombatState is { } cs && Random.Shared.NextSingle() < 0.5f)
                pool = SpeechScenes.UrgePool(cs.Hand.Cards.Count, cs.Energy, state!.RoundNumber);
        }
        catch { }
        SpeechDirector.SayRandom("turn", pool);
    }
}
