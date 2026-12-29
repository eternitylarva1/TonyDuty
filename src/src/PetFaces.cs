namespace TonyDuty;

internal enum PetFace { Default, Smirk, Disdain, Surprised, Pout }

/// <summary>Everyday appearance selection only; never changes motion or combat reactions.</summary>
internal static class PetFaces
{
    internal static string ResourceName(PetFace face) => face switch
    {
        PetFace.Default => "TonyDuty.TonyHead.png",
        PetFace.Smirk => "TonyDuty.TonySmirk.png",
        PetFace.Disdain => "TonyDuty.TonyDisdain.png",
        PetFace.Surprised => "TonyDuty.TonySurprised.png",
        PetFace.Pout => "TonyDuty.TonyPout.png",
        _ => throw new ArgumentOutOfRangeException(nameof(face), face, "Unknown pet face.")
    };

    internal static PetFace Choose(PetMotion motion)
    {
        if (motion.PointerDown) return motion.Dragged ? PetFace.Surprised : PetFace.Disdain;
        if (motion.Falling || motion.WobbleRemaining > 0) return PetFace.Pout;
        if (motion.PokeActive) return PetFace.Disdain;
        if (motion.IdleActive) return PetFace.Smirk;
        return PetFace.Default;
    }
}
