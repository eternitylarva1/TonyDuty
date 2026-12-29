namespace TonyDuty;

internal enum DutyPhase { OffDuty, OnDuty }

/// <summary>
/// 他默认就在上班，只是隔一阵子会去歇一会儿。
/// 「两周上一次班」说的是他懒，不是说他真的两周才露一次面。
/// 所有节奏参数都集中在这里，改这一处就能调他的手感。
/// </summary>
internal static class DutyState
{
    // 上这么久的班，他才想起来歇一会儿（秒）。
    private const float WorkMinSeconds = 100f;
    private const float WorkMaxSeconds = 220f;

    // 歇多久就回来（秒）。
    private const float RestMinSeconds = 20f;
    private const float RestMaxSeconds = 50f;

    // 战斗里他不走开；到点了先往后推一推，打完再歇。
    private const float BusyRetrySeconds = 12f;

    private static long _lastTickMs;
    private static float _remaining = NextWorkDelay();

    internal static DutyPhase Phase { get; private set; } = DutyPhase.OnDuty;

    internal static bool IsOnDuty => Phase == DutyPhase.OnDuty;

    /// <summary>休假时点他、上班时点他，说的是两句不同的话。</summary>
    internal static string ClickSpeechKey => IsOnDuty ? PetSpeech.Click : PetSpeech.OffDutyClick;

    internal static void Reset()
    {
        Phase = DutyPhase.OnDuty;
        _remaining = NextWorkDelay();
        _lastTickMs = 0;
    }

    /// <summary>DevConsole 用：直接切上班 / 休假。</summary>
    internal static void SetPhase(DutyPhase phase)
    {
        Phase = phase;
        _remaining = phase == DutyPhase.OnDuty ? NextWorkDelay()
            : RestMinSeconds + Random.Shared.NextSingle() * (RestMaxSeconds - RestMinSeconds);
        Godot.GD.Print("[TonyDuty] duty phase set to " + phase);
    }

    /// <summary>用真实时间推进，多个桌宠实例同时调用也不会加速。</summary>
    /// <param name="mayRest">此刻能不能去歇会儿（战斗中就不走开）。</param>
    internal static void Tick(bool mayRest)
    {
        long now = System.Environment.TickCount64;
        if (_lastTickMs == 0)
        {
            _lastTickMs = now;
            return;
        }
        float delta = Math.Min((now - _lastTickMs) / 1000f, 0.5f);
        _lastTickMs = now;
        if (delta <= 0) return;

        _remaining -= delta;
        if (_remaining > 0) return;

        if (!IsOnDuty)
        {
            GoOnDuty();
            return;
        }
        if (!mayRest)
        {
            _remaining = BusyRetrySeconds;
            return;
        }
        GoOffDuty();
    }

    private static void GoOnDuty()
    {
        Phase = DutyPhase.OnDuty;
        _remaining = NextWorkDelay();
    }

    private static void GoOffDuty()
    {
        Phase = DutyPhase.OffDuty;
        _remaining = RestMinSeconds + Random.Shared.NextSingle() * (RestMaxSeconds - RestMinSeconds);
    }

    private static float NextWorkDelay()
        => WorkMinSeconds + Random.Shared.NextSingle() * (WorkMaxSeconds - WorkMinSeconds);
}
