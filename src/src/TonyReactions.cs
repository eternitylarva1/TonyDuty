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

    // This is the real HP-damage operation, including unpowered/self damage.
    // Max-HP changes and revival assignments use other methods and do not react.
    [HarmonyPatch(typeof(Creature), nameof(Creature.LoseHpInternal))]
    private static class ObserveHpDamagePatch
    {
        private static void Prefix(Creature __instance, out int __state) => __state = __instance.CurrentHp;

        private static void Postfix(Creature __instance, int __state)
        {
            if (__instance.CurrentHp >= __state || !IsLocalPlayer(__instance)) return;
            if (DutyState.IsOnDuty && FavorTracker.Roll(0.75f))
                TonySprite.React(TonyExpression.Laugh);
            FavorTracker.OnPlayerHurt();
        }
    }
}
