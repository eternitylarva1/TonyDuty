namespace TonyDuty;

/// <summary>
/// 旧的二选一事件（DutyEvent）已并入 TriggerPool 事件池：
/// 翻卡组 → 作者报点 / 卡组点评；削个怪 → 削个怪；调一张牌 → 作者改手牌（hand_patch）。
/// 这里只保留一个空壳，避免旧引用/旧测试编译失败。
/// </summary>
internal static class DutyEvent
{
    internal static bool Ready() => false;
}
