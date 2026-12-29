using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace TonyDuty;

// Observe the committed deck-removal command, not selection UI or generic pile
// changes (which also include transforms, discards and combat exhaustion).
[HarmonyPatch(typeof(CardPileCmd), nameof(CardPileCmd.RemoveFromDeck),
    new[] { typeof(IReadOnlyList<CardModel>), typeof(bool) })]
internal static class CardRemovalSpeech
{
    private sealed record Candidate(CardModel Card, CardPile Deck);

    private static void Prefix(IReadOnlyList<CardModel> cards, out Candidate[] __state)
    {
        __state = [];
        try
        {
            __state = cards.Where(card => LocalContext.IsMine(card) && card.Pile?.Type == PileType.Deck)
                .Select(card => new Candidate(card, card.Pile!)).ToArray();
        }
        catch { } // Optional decoration must never prevent the original removal.
    }

    private static void Postfix(ref Task __result, Candidate[]? __state)
    {
        if (__result is not null && __state is { Length: > 0 })
            __result = AfterRemoval(__result, __state);
    }

    private static async Task AfterRemoval(Task original, Candidate[] candidates)
    {
        // Preserve the original completion/fault/cancellation for the caller.
        // Only the list overload is patched, so single-card calls cannot double-fire.
        await original;
        try
        {
            foreach (Candidate candidate in candidates)
            {
                if (candidate.Deck.Cards.Contains(candidate.Card)) continue;
                FavorTracker.OnCardRemoved(candidate.Card);
                if (DutyState.IsOnDuty && FavorTracker.Roll(0.6f))
                    TonySprite.SayAfterCardRemoval();
            }
        }
        catch { } // A bubble failure must not change the result of a successful removal.
    }
}
