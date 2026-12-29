using BaseLib.Config;

namespace TonyDuty;

/// <summary>
/// BaseLib「模组配置」主设置页。属性名即静态属性（TonySettings），中文字段名会按 BaseLib 的 Slugify 规则
/// 生成本地化 key（TONYDUTY-&lt;SLUG&gt;.title）。本地化文件缺失时 BaseLib 回退显示属性名本身。
/// </summary>
public sealed class TonyModConfig : SimpleModConfig
{
    [ConfigSection("桌宠停驻")]
    [ConfigSlider(0, 100, 5, Format = "{0:0}")]
    public static double 桌宠移动时间占比百分比
    {
        get => TonySettings.PetRestPercent;
        set => Store(TonySettings.PetRestPercent, (int)Math.Round(value), v => TonySettings.PetRestPercent = v);
    }

    [ConfigSlider(1, 20, 1, Format = "{0:0}")]
    public static double 停驻最短秒数
    {
        get => TonySettings.PetRestMinSeconds;
        set => Store(TonySettings.PetRestMinSeconds, (int)Math.Round(value), v => TonySettings.PetRestMinSeconds = v);
    }

    [ConfigSlider(1, 25, 1, Format = "{0:0}")]
    public static double 停驻最长秒数
    {
        get => TonySettings.PetRestMaxSeconds;
        set => Store(TonySettings.PetRestMaxSeconds, (int)Math.Round(value), v => TonySettings.PetRestMaxSeconds = v);
    }

    public static bool 事件发生时冲刺
    {
        get => TonySettings.EventSprint;
        set => Store(TonySettings.EventSprint, value, v => TonySettings.EventSprint = v);
    }

    [ConfigSection("台词与好感")]
    [ConfigSlider(0, 100, 5, Format = "{0:0}")]
    public static double 台词频率百分比
    {
        get => TonySettings.SpeechPercent;
        set => Store(TonySettings.SpeechPercent, (int)Math.Round(value), v => TonySettings.SpeechPercent = v);
    }

    public static bool 好感影响事件选择
    {
        get => TonySettings.FavorAffectsEvents;
        set => Store(TonySettings.FavorAffectsEvents, value, v => TonySettings.FavorAffectsEvents = v);
    }

    public static bool 头上显示关系档位
    {
        get => TonySettings.ShowTier;
        set => Store(TonySettings.ShowTier, value, v => TonySettings.ShowTier = v);
    }

    [ConfigSection("整蛊事件")]
    public static bool 事件总开关
    {
        get => TonySettings.EventsMaster;
        set => Store(TonySettings.EventsMaster, value, v => TonySettings.EventsMaster = v);
    }

    [ConfigSlider(0, 100, 5, Format = "{0:0}")]
    public static double 事件频率百分比
    {
        get => TonySettings.EventFreqPercent;
        set => Store(TonySettings.EventFreqPercent, (int)Math.Round(value), v => TonySettings.EventFreqPercent = v);
    }

    [ConfigSection("音量")]
    [ConfigSlider(0, 100, 5, Format = "{0:0}")]
    public static double 桌宠音量百分比
    {
        get => TonySettings.VolumePercent;
        set
        {
            int next = (int)Math.Round(value);
            Store(TonySettings.VolumePercent, next, v => TonySettings.VolumePercent = v);
            PetAudioSettings.SetVolume(next / 100f);
        }
    }

    private static void Store<T>(T current, T next, Action<T> apply)
    {
        if (Equals(current, next)) return;
        apply(next);
    }
}
