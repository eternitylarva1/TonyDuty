using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Runs;

namespace TonyDuty;

internal enum DutyEventKind { Deck, Monster, Card }

/// <summary>
/// 他偶尔会主动过来问你一件事，两个选项，一个"要"一个"不要"。
/// 界面走的是知识恶魔那套二选一的思路：两张牌摆在你面前，挑一张。
/// 这里只影响好感度和台词，不动任何卡和怪——先让它稳定跑起来。
/// </summary>
internal static class DutyEvent
{
    internal readonly record struct Definition(
        DutyEventKind Kind,
        string QuestionKey,
        string AcceptKey,
        int AcceptDelta,
        int DeclineDelta,
        float AcceptWeight);

    private static readonly Definition[] Table =
    [
        // 翻你卡组：卡组够厚他才满意，薄了他当场就不高兴。
        new(DutyEventKind.Deck, PetSpeech.EventDeckQ, PetSpeech.EventDeckYes, 2, -1, 1f),
        // 削怪：他手痒。答应了就高兴，不答应也不至于翻脸。
        new(DutyEventKind.Monster, PetSpeech.EventMonsterQ, PetSpeech.EventMonsterYes, 1, -1, 1f),
        // 调牌：他最想干的事，被答应一次能记很久。
        new(DutyEventKind.Card, PetSpeech.EventCardQ, PetSpeech.EventCardYes, 2, -1, 1f)
    ];

    private const long CooldownMs = 150_000;

    private static long _lastEventMs = long.MinValue / 2;

    internal static Definition Pick()
    {
        int index = Random.Shared.Next(Table.Length);
        return Table[index];
    }

    internal static bool Ready()
        => Environment.TickCount64 - _lastEventMs >= CooldownMs;

    internal static void Resolve(Definition definition, bool accepted)
    {
        _lastEventMs = Environment.TickCount64;
        try
        {
            int delta = accepted ? definition.AcceptDelta : definition.DeclineDelta;

            // 翻卡组这一条要看他实际抓了多少牌，不能只看他嘴上答不答应。
            if (definition.Kind == DutyEventKind.Deck && accepted)
            {
                int deckSize = DeckSize();
                delta = deckSize >= 20 ? 2 : -2;
            }

            FavorState.Add(delta, "event_" + definition.Kind);
            TonySprite.SayKey(accepted ? definition.AcceptKey : PetSpeech.EventNo);
        }
        catch { }
    }

    private static int DeckSize()
    {
        try
        {
            if (RunManager.Instance is { } run
                && run.DebugOnlyGetState() is { } state
                && state.Players.Count > 0)
                return CardPile.GetCards(state.Players[0], PileType.Deck).Count();
        }
        catch { }
        return 0;
    }
}
