using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.ValueProps;

namespace TonyDuty;

public readonly record struct BlockObservation(decimal Damage, decimal Blocked);

/// <summary>Read-only whole-attack observation. It never queues or applies stun.</summary>
public static class BlockObserver
{
    private static readonly AsyncLocal<AttackObservation?> CurrentAttack = new();

    public static bool IsFullyBlocked(IEnumerable<BlockObservation> hits)
    {
        bool sawDamage = false;
        foreach (BlockObservation hit in hits)
        {
            if (hit.Damage < 0m || hit.Blocked < 0m) return false;
            if (hit.Damage == 0m) continue;
            sawDamage = true;
            if (hit.Blocked < hit.Damage) return false;
        }
        return sawDamage;
    }

    private sealed class AttackObservation(AttackCommand command)
    {
        public AttackCommand Command { get; } = command;
        public List<BlockObservation> Hits { get; } = new();
        public bool HitLocalPlayer { get; set; }
    }

    private sealed record ExecutionScope(AttackObservation? Previous, AttackObservation? Observation);

    private static bool IsEnemyAttack(AttackCommand command)
        => command.Attacker is { IsMonster: true, Side: CombatSide.Enemy }
            && command.DamageProps.IsPoweredAttack()
            && !command.DamageProps.HasFlag(ValueProp.Unblockable);

    private static async Task<AttackCommand> ObserveCompletion(
        Task<AttackCommand> original, AttackObservation observation)
    {
        AttackCommand result = await original;
        if (observation.Command.Attacker is not { IsAlive: true, Side: CombatSide.Enemy,
                Monster: not null, CombatState: not null }) return result;
        bool fullyBlocked;
        lock (observation.Hits) fullyBlocked = IsFullyBlocked(observation.Hits);
        if (fullyBlocked && observation.HitLocalPlayer)
        {
            bool bowlbug = FavorTracker.IsBowlbugRock(observation.Command.Attacker);
            if (DutyState.IsOnDuty && FavorTracker.Roll(0.7f))
                TonySprite.React(TonyExpression.Angry);
            FavorTracker.OnFullyBlocked(bowlbug);
        }
        return result;
    }

    [HarmonyPatch(typeof(AttackCommand), nameof(AttackCommand.Execute))]
    private static class ObserveAttackPatch
    {
        private static void Prefix(AttackCommand __instance, out ExecutionScope __state)
        {
            AttackObservation? observation = IsEnemyAttack(__instance)
                ? new AttackObservation(__instance) : null;
            __state = new ExecutionScope(CurrentAttack.Value, observation);
            // A nested attack owns a separate scope, including player counterattacks.
            CurrentAttack.Value = observation;
        }

        private static void Postfix(ref Task<AttackCommand> __result, ExecutionScope? __state)
        {
            if (__state is null) return;
            CurrentAttack.Value = __state.Previous;
            if (__state.Observation is { } observation)
                __result = ObserveCompletion(__result, observation);
        }

        private static Exception? Finalizer(Exception? __exception, ExecutionScope? __state)
        {
            if (__state is not null) CurrentAttack.Value = __state.Previous;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Creature), nameof(Creature.DamageBlockInternal))]
    private static class ObserveAbsorptionPatch
    {
        private static void Postfix(Creature __instance, decimal amount, ValueProp props, decimal __result, object[] __args)
        {
            AttackObservation? observation = CurrentAttack.Value;
            if (observation is null || (__args.Length > 2 && __args[2] is true) || !props.IsPoweredAttack()
                || props.HasFlag(ValueProp.Unblockable) || __instance.Side != CombatSide.Player) return;
            lock (observation.Hits)
            {
                observation.Hits.Add(new BlockObservation(amount, __result));
                if (amount > 0m && TonyReactions.IsLocalPlayer(__instance)) observation.HitLocalPlayer = true;
            }
        }
    }
}
