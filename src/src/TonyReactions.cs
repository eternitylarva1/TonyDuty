using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.TestSupport;

namespace TonyDuty;

internal enum TonyExpression { Laugh, Angry }

internal static class TonyReactions
{
    internal static bool IsLocalPlayer(Creature creature)
        => !TestMode.IsOn && LocalContext.IsMe(creature);

    // 掉血观察：记录「损失来源」是不是敌方攻击（由 AttackCommand.Execute 的补丁在调用前标记），
    // 这样自伤与敌方伤害能区分，而不是永远被前面的过滤条件误判为自伤。
    internal static bool DamageFromEnemyAttack { get; private set; }

    private sealed class EnemyScope
    {
        public bool WasEnemy;
    }

    [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Commands.Builders.AttackCommand), "Execute")]
    private static class EnemyDamageScopePatch
    {
        [HarmonyPrefix]
        private static void Prefix(object __instance, ref EnemyScope __state)
        {
            __state = new EnemyScope { WasEnemy = DamageFromEnemyAttack };
            try
            {
                var attacker = AttackerOf(__instance);
                DamageFromEnemyAttack = attacker != null && attacker.IsMonster;
            }
            catch
            {
                DamageFromEnemyAttack = false;
            }
        }

        [HarmonyFinalizer]
        private static void Finalizer(EnemyScope? __state)
        {
            DamageFromEnemyAttack = __state?.WasEnemy ?? false;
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
            bool fromEnemy = DamageFromEnemyAttack;

            if (DutyState.IsOnDuty)
            {
                // 掉血台词：自伤 / 敌方伤害分开说。
                bool selfInflicted = !fromEnemy;
                string[] pool = SpeechScenes.HurtPool(selfInflicted, amount, __instance.CurrentHp);
                if (SpeechDirector.SayRandom("hurt", pool))
                    TonySprite.React(TonyExpression.Laugh);
            }

            // 好感记账：统一走 OnPlayerHurt（每场封顶 +3）。
            // 盛碗虫头槌被完全挡下的专属结算仍由 BlockObserver/OnFullyBlocked 负责，未挡下不给额外分。
            FavorTracker.OnPlayerHurt();
        }
    }
}
