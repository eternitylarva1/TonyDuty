using System.Globalization;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;

namespace TonyDuty;

/// <summary>
/// DevConsole 命令 tony：
///   tony / tony help              列出子命令
///   tony trigger &lt;eventId&gt;       强制触发指定事件
///   tony favor &lt;0-100&gt;           设置好感
///   tony duty on|off              切换上班/休假
///   tony list                     列出事件 id 与名称
///   tony status                   显示好感/档位/上班状态/是否战斗/回合
///   tony reset                    重置本局好感与事件计数
/// </summary>
public sealed class TonyConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "tony";
    public override string Args => "[help|trigger <eventId>|favor <0-100>|duty on|off|list|status|reset]";
    public override string Description => "东尼值班调试命令（事件 / 好感 / 上班状态）";
    public override bool IsNetworked => false;
    public override bool DebugOnly => true;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        try
        {
            if (args.Length == 0 || args[0].Equals("help", StringComparison.OrdinalIgnoreCase))
                return new CmdResult(true, HelpText());

            string sub = args[0].ToLowerInvariant();
            switch (sub)
            {
                case "trigger":
                case "event":
                    if (args.Length < 2) return new CmdResult(false, "用法：tony trigger <eventId>（tony list 查看 id）");
                    return new CmdResult(true, AuthorInterventions.ForceEvent(args[1]));

                case "favor":
                    if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                        return new CmdResult(false, "用法：tony favor <0-100>");
                    if (value < 0 || value > 100) return new CmdResult(false, "好感范围 0–100。");
                    FavorState.SetValue(value);
                    return new CmdResult(true, "好感已设为 " + FavorState.Value + "（" + FavorState.TierName + "）。");

                case "duty":
                    if (args.Length < 2) return new CmdResult(false, "用法：tony duty on|off");
                    string mode = args[1].ToLowerInvariant();
                    if (mode == "on") { DutyState.SetPhase(DutyPhase.OnDuty); return new CmdResult(true, "已切到上班。"); }
                    if (mode == "off") { DutyState.SetPhase(DutyPhase.OffDuty); return new CmdResult(true, "已切到休假。"); }
                    return new CmdResult(false, "用法：tony duty on|off");

                case "list":
                    {
                        var sb = new System.Text.StringBuilder();
                        sb.Append("东尼值班事件池（").Append(TriggerPool.Events.Length).Append(" 条）：");
                        foreach (TriggerPool.EventDef def in TriggerPool.Events)
                            sb.Append('\n').Append(def.Id).Append("  ").Append(def.Label);
                        return new CmdResult(true, sb.ToString());
                    }

                case "status":
                    {
                        var combat = CombatManager.Instance;
                        bool inCombat = combat is { IsInProgress: true };
                        int round = 0;
                        try
                        {
                            CombatState? state = combat?.DebugOnlyGetState();
                            if (state is not null) round = state.RoundNumber;
                        }
                        catch { }
                        return new CmdResult(true,
                            "好感 " + FavorState.Value + "（" + FavorState.TierName + "）；"
                            + (DutyState.IsOnDuty ? "上班中" : "休假中") + "；"
                            + (inCombat ? "战斗中" : "非战斗") + "；回合 " + round);
                    }

                case "reset":
                    FavorState.Reset();
                    AuthorInterventions.ResetRun();
                    return new CmdResult(true, "已重置本局好感（50）与事件计数。");

                default:
                    return new CmdResult(false, "未知子命令：" + args[0] + "。\n" + HelpText());
            }
        }
        catch (Exception error)
        {
            return new CmdResult(false, "tony 命令失败：" + error.GetType().Name + ": " + error.Message);
        }
    }

    private static string HelpText()
        => "tony 子命令：\n"
         + "  tony help                  列出子命令\n"
         + "  tony trigger <eventId>     强制触发指定事件\n"
         + "  tony favor <0-100>         设置好感\n"
         + "  tony duty on|off           切换上班/休假\n"
         + "  tony list                  列出事件 id 与名称\n"
         + "  tony status                显示好感/档位/上班状态/是否战斗/回合\n"
         + "  tony reset                 重置本局好感与事件计数";
}
