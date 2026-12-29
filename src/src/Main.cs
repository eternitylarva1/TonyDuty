using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.TestSupport;
using Sts2ModSafety;

namespace TonyDuty;

[ModInitializer(nameof(Initialize))]
public static class Main
{
    public const string Id = "TonyDuty";
    public const string PublicGameHash = "A1F9E653F1E28E4076558FEE1E60D218619CB7E057B887C6417F62C62C6D7A52";
    public const string BetaGameHash = "0861BFA1DF347538D932F22D580E75420F08082792EB914E53B4882764ACDBE9";
    private static bool _initialized;

    public static string SelectSupportedBranch(string gameHash) => gameHash.ToUpperInvariant() switch
    {
        PublicGameHash => "public v0.107.1",
        SupportedGameGate.Public1111Hash => "public v0.111.1",
        BetaGameHash => "public-beta v0.111.0",
        SupportedGameGate.Beta1140Hash => "public-beta v0.114.0",
        SupportedGameGate.Public1150Hash => "public v0.115.0",
        _ => throw new NotSupportedException("东尼值班 0.8.8 未适配当前游戏程序集；支持 public v0.107.1、v0.111.1、v0.115.0 与 public-beta v0.111.0、v0.114.0。"
            + " Unsupported sts2.dll SHA256: " + gameHash)
    };

    public static void Initialize()
    {
        if (!IsSupported()) return;
        InitializeSupported();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void InitializeSupported()
    {
        ApplySupportedPatches();
        if (TestMode.IsOn) return;
        TonyConfigBootstrap.TryRegister();
        TonySprite.AttachExistingRun();
        GD.Print("[TonyDuty] Loaded: interactive floating pet and expressive reactions. Voice assets pending.");
    }

    // Kept separate so managed integration checks never initialize a Godot host.
    public static void ApplyPatches()
    {
        if (_initialized) return;
        if (!IsSupported()) return;
        ApplySupportedPatches();
    }

    private static bool IsSupported()
    {
        var compatibility = SupportedGameGate.Check(typeof(ModInitializerAttribute).Assembly, "0.107.1", "0.111.0", "0.111.1", "0.114.0", "0.115.0");
        if (compatibility.Allowed) return true;
        Console.WriteLine("[TonyDuty] Disabled on this unverified game version: " + compatibility.Detail);
        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ApplySupportedPatches()
    {
        if (_initialized) return;
        var harmony = new Harmony(Id);
        try
        {
            harmony.PatchAll(Assembly.GetExecutingAssembly());
        }
        catch
        {
            harmony.UnpatchAll(Id);
            throw;
        }
        _initialized = true;
    }
}
