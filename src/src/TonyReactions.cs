using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.TestSupport;

namespace TonyDuty;

internal enum TonyExpression { Laugh, Angry }

internal static class TonyReactions
{
    internal static bool IsLocalPlayer(Creature creature)
        => !TestMode.IsOn && LocalContext.IsMe(creature);

    // 掉血来源分类：按异步调用链而不是全局共享字段判断。
    // AttackCommand.Execute 的前缀把「本次攻击的发动者」压进当前异步上下文；
    // LoseHpInternal 的 Postfix 读取它，天然按每条 async 链隔离，不会互相污染。
    private static readonly AsyncLocal<Creature?> CurrentAttacker = new();

    [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Commands.Builders.AttackCommand), "Execute")]
    private static class AttackScopePatch
    {
        private static void Prefix(object __instance, out object? __state)
        {
            __state = CurrentAttacker.Value;
            CurrentAttacker.Value = AttackerOf(__instance);
        }

        private static void Finalizer(object? __state)
        {
            CurrentAttacker.Value = __state as Creature;
        }

        private static Creature? AttackerOf(object? cmd)
        {
            if (cmd == null) return null;
            try
            {
                var prop = cmd.GetType().GetProperty("Attacker");
                return prop?.GetValue(cmd) as Creature;
            }
            catch { return null; }
        }
    }

    // This is the real HP-damage operation, including unpowered/self damage.
    // Max-HP changes and revival assignments use other methods and do not react.
    [HarmonyPatch(typeof(Creature), nameof(Creature.LoseHpInternal))]
    private static class ObserveHpDamagePatch
    {
        private static void Prefix(Creature __instance, out int __state) => __state = __instance.CurrentHp;

        private static void Postfix(Creature __instance, int __state)
        {
            if (__instance.CurrentHp >= __state || !IsLocalPlayer(__instance)) return;

            int amount = __state - __instance.CurrentHp;
            var attacker = CurrentAttacker.Value;
            bool fromEnemy = attacker != null && attacker.IsMonster && !ReferenceEquals(attacker, __instance);

            if (DutyState.IsOnDuty)
            {
                // 掉血台词：自伤（环境/反伤/自己）与敌方攻击分开说。
                bool selfInflicted = !fromEnemy;
                string[] pool = SpeechScenes.HurtPool(selfInflicted, amount, __instance.CurrentHp);
                if (SpeechDirector.SayRandom("hurt", pool))
                    TonySprite.React(TonyExpression.Laugh);

                // 极高伤害：扣除量与最大生命比很大的情况（只在真的掉了这么多血时说）
                if (amount >= 20 && __instance.MaxHp > 0 && amount * 4 >= __instance.MaxHp)
                    SpeechDirector.SayRandom("huge_damage", SpeechScenes.HugeDamage);
            }

            // 好感记账：统一走 OnPlayerHurt（每场封顶 +3）。
            // 盛碗虫头槌被完全挡下的专属结算仍由 BlockObserver/OnFullyBlocked 负责，未挡下不给额外分。
            FavorTracker.OnPlayerHurt();
        }
    }
}
