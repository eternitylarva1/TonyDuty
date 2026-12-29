namespace TonyDuty;

/// <summary>
/// 好感度：0 到 100，起手 50，每局重置。
/// 它不影响任何战斗数值，只决定他说什么话、用什么语气。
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

    internal static string TierName => Value switch
    {
        <= 19 => "拉黑",
        <= 39 => "失望",
        <= 59 => "观察",
        <= 79 => "熟识",
        _ => "偏爱"
    };

    /// <summary>每局开头都回到 50。上一局他记不记仇，看你怎么玩这一局。</summary>
    internal static void Reset()
    {
        _value = Start;
        _pending = 0;
        _lastCommentMs = 0;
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
        _pending = 0;
        TonySprite.SayKey(_value < Start
            ? (big ? PetSpeech.FavorDownBig : PetSpeech.FavorDown)
            : (big ? PetSpeech.FavorUpBig : PetSpeech.FavorUp));
    }

    /// <summary>回合结束时的随口一句，纯装饰，不改数值。</summary>
    internal static void TryTurnComment(float chance)
    {
        if (!DutyState.IsOnDuty) return;
        if (Random.Shared.NextSingle() >= chance) return;
        TonySprite.SayKey(Value <= 39 ? PetSpeech.TurnCommentLow : PetSpeech.TurnComment);
    }
}
