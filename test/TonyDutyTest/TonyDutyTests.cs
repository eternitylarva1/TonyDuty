using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using TestTheSpire;
using Xunit;

namespace TonyDutyTest;

public sealed class TonyDutyTests : CombatTestSuite
{
    protected override void ConfigureBattle(CombatTestBattleBuilder battle)
    {
        battle
            .Player<Ironclad>()
            .AddEnemy<BigDummy>()
            .WithSeed("tonyduty-probe");
    }

    private static Assembly ModAssembly()
        => AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "TonyDuty")
           ?? Assembly.Load("TonyDuty");

    private static Type ModType(string name)
    {
        Type? t = ModAssembly().GetType(name);
        Assert.NotNull(t);
        return t!;
    }

    private static object? CallStatic(string typeName, string methodName, params object?[] args)
    {
        MethodInfo? m = ModType(typeName).GetMethod(
            methodName,
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.NotNull(m);
        return m!.Invoke(null, args);
    }

    private static int Favor()
    {
        PropertyInfo? p = ModType("TonyDuty.FavorState").GetProperty(
            "Value",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.NotNull(p);
        return (int)p!.GetValue(null)!;
    }

    /// <summary>跑一张牌，满足测试框架"每个测试至少执行一个战斗动作"的要求。</summary>
    private async Task WarmUp()
    {
        var enemy = EnemyAt(0);
        var strike = await AddToHand<StrikeIronclad>();
        await Play(strike, enemy);
    }

    [Fact]
    public async Task Mod_assembly_is_loaded()
    {
        await WarmUp();

        Assert.Equal("TonyDuty", ModAssembly().GetName().Name);
        Assert.NotNull(ModType("TonyDuty.FavorTracker"));
        Assert.NotNull(ModType("TonyDuty.FavorState"));
        Assert.NotNull(ModType("TonyDuty.DutyState"));
    }

    [Fact]
    public async Task Harmony_patches_are_live()
    {
        await WarmUp();

        Type[] targets =
        [
            typeof(CardReward),
            typeof(CardPileCmd),
            typeof(RunManager),
            typeof(CloneRestSiteOption),
            typeof(DollysMirror),
            typeof(MegaCrit.Sts2.Core.Nodes.Rooms.NRestSiteRoom),
            typeof(MegaCrit.Sts2.Core.Nodes.Screens.Settings.NSettingsPanel),
            typeof(MegaCrit.Sts2.Core.Entities.Cards.CardPile),
            typeof(MegaCrit.Sts2.Core.Nodes.Rooms.NStandardMerchantRoom),
            typeof(MegaCrit.Sts2.Core.Nodes.Rooms.NBlitzMerchantRoom),
            typeof(HealRestSiteOption)
        ];

        var missing = new List<string>();
        foreach (Type t in targets)
        {
            bool patched = t
                .GetMethods(BindingFlags.Instance | BindingFlags.Static
                            | BindingFlags.Public | BindingFlags.NonPublic)
                .Any(m => Harmony.GetPatchInfo(m) is not null);

            if (!patched) missing.Add(t.FullName ?? t.Name);
        }

        Assert.True(missing.Count == 0, "没有打上补丁的类型：" + string.Join(", ", missing));
    }

    [Fact]
    public async Task Duty_defaults_to_on_duty()
    {
        await WarmUp();

        PropertyInfo? onDuty = ModType("TonyDuty.DutyState").GetProperty(
            "IsOnDuty",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.NotNull(onDuty);
        Assert.True((bool)onDuty!.GetValue(null)!);
    }

    [Fact]
    public async Task Favor_starts_at_fifty_and_moves_by_the_scoring_table()
    {
        await WarmUp();

        CallStatic("TonyDuty.FavorState", "Reset");
        Assert.Equal(50, Favor());

        // 13. 拿一张牌 +1
        CallStatic("TonyDuty.FavorTracker", "OnCardPicked");
        Assert.Equal(51, Favor());

        // 2. 掉血 +1（本场还没掉过，不会被封顶吃掉）
        CallStatic("TonyDuty.FavorTracker", "OnPlayerHurt");
        Assert.Equal(52, Favor());

        // 1. 完全挡下一次攻击 −3
        CallStatic("TonyDuty.FavorTracker", "OnFullyBlocked", false);
        Assert.Equal(49, Favor());

        // 15. 跳过奖励 −2
        CallStatic("TonyDuty.FavorTracker", "OnCardSkipped");
        Assert.Equal(47, Favor());
    }

    [Fact]
    public async Task Favor_never_leaves_the_zero_to_hundred_range()
    {
        await WarmUp();

        CallStatic("TonyDuty.FavorState", "Reset");
        for (int i = 0; i < 30; i++) CallStatic("TonyDuty.FavorTracker", "OnCardSkipped");

        Assert.True(Favor() >= 0);
        Assert.InRange(Favor(), 0, 50);

        CallStatic("TonyDuty.FavorState", "Reset");
        Assert.Equal(50, Favor());
    }

    [Fact]
    public async Task Favor_label_and_face_paths_do_not_throw_in_headless()
    {
        await WarmUp();

        CallStatic("TonyDuty.FavorState", "Reset");
        CallStatic("TonyDuty.FavorState", "TryTurnComment", 1.0f);
        Assert.Equal(50, Favor());
    }

    [Fact]
    public async Task Interventions_respect_act_and_run_budgets()
    {
        await WarmUp();

        Type interventions = ModType("TonyDuty.Interventions");
        interventions.GetMethod("ResetRun", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(null, null);
        MethodInfo tryClaim = interventions.GetMethod("TryClaim",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        object kind = Enum.Parse(ModType("TonyDuty.InterventionKind"), "Direct");

        bool Claim(int act)
            => (bool)tryClaim.Invoke(null, new object?[] { "probe", kind, 2, 1, act, 0L, 1f })!;

        Assert.True(Claim(0));
        Assert.False(Claim(0));
        Assert.True(Claim(1));
        Assert.False(Claim(1));
    }

    [Fact]
    public async Task Appearance_roll_spends_the_budget_when_it_misses()
    {
        await WarmUp();

        Type interventions = ModType("TonyDuty.Interventions");
        interventions.GetMethod("ResetRun", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(null, null);
        MethodInfo tryClaim = interventions.GetMethod("TryClaim",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        object kind = Enum.Parse(ModType("TonyDuty.InterventionKind"), "Asked");

        bool first = (bool)tryClaim.Invoke(null, new object?[] { "probe_roll", kind, 1, 1, 0, 0L, 0f })!;
        bool second = (bool)tryClaim.Invoke(null, new object?[] { "probe_roll", kind, 1, 1, 0, 0L, 1f })!;
        Assert.False(first);
        Assert.False(second);
    }

    [Fact]
    public async Task Trigger_settings_gate_nodes_and_events()
    {
        await WarmUp();

        CallStatic("TonyDuty.InterventionSettings", "SetNodeChance", "combat_start", 0f);
        CallStatic("TonyDuty.InterventionSettings", "SetNodeEnabled", "combat_start", true);
        Assert.Equal(0f, (float)CallStatic("TonyDuty.InterventionSettings", "NodeChance", "combat_start")!);
        Assert.Equal(true, CallStatic("TonyDuty.InterventionSettings", "NodeEnabled", "combat_start"));
        CallStatic("TonyDuty.TriggerPool", "ResetRun");
        Assert.Null(CallStatic("TonyDuty.TriggerPool", "TryNode", "combat_start", 0, null));

        CallStatic("TonyDuty.InterventionSettings", "SetNodeEnabled", "combat_start", false);
        CallStatic("TonyDuty.InterventionSettings", "SetNodeChance", "combat_start", 1f);
        Assert.Equal(false, CallStatic("TonyDuty.InterventionSettings", "NodeEnabled", "combat_start"));
        CallStatic("TonyDuty.TriggerPool", "ResetRun");
        Assert.Null(CallStatic("TonyDuty.TriggerPool", "TryNode", "combat_start", 0, null));

        CallStatic("TonyDuty.InterventionSettings", "SetNodeEnabled", "combat_start", true);
        string[] combatEvents = { "bowlbug_buff", "hand_slot", "find_item", "author_patch", "version_beta" };
        foreach (string id in combatEvents)
            CallStatic("TonyDuty.InterventionSettings", "SetEventEnabled", id, false);
        CallStatic("TonyDuty.TriggerPool", "ResetRun");
        Assert.Null(CallStatic("TonyDuty.TriggerPool", "TryNode", "combat_start", 0, null));

        CallStatic("TonyDuty.InterventionSettings", "SetEventChance", "infinite_patch", 0f);
        CallStatic("TonyDuty.TriggerPool", "ResetRun");
        Assert.Equal(false, CallStatic("TonyDuty.TriggerPool", "TryConditional", "infinite_patch", 0));

        CallStatic("TonyDuty.InterventionSettings", "SetNodeChance", "combat_start", 0.2f);
        foreach (string id in combatEvents)
            CallStatic("TonyDuty.InterventionSettings", "SetEventEnabled", id, true);
        CallStatic("TonyDuty.InterventionSettings", "SetEventChance", "infinite_patch", 1f);
    }

    [Fact]
    public async Task Trigger_node_can_pick_an_event_and_respects_caps()
    {
        await WarmUp();

        CallStatic("TonyDuty.InterventionSettings", "SetNodeChance", "combat_start", 1f);
        CallStatic("TonyDuty.InterventionSettings", "SetNodeEnabled", "combat_start", true);
        string[] others = { "hand_slot", "find_item", "author_patch", "version_beta" };
        foreach (string id in others)
            CallStatic("TonyDuty.InterventionSettings", "SetEventEnabled", id, false);
        CallStatic("TonyDuty.InterventionSettings", "SetEventEnabled", "bowlbug_buff", true);
        CallStatic("TonyDuty.TriggerPool", "ResetRun");

        string? first = (string?)CallStatic("TonyDuty.TriggerPool", "TryNode", "combat_start", 0, null);
        Assert.Equal("bowlbug_buff", first);
        Assert.Null(CallStatic("TonyDuty.TriggerPool", "TryNode", "combat_start", 0, null));

        CallStatic("TonyDuty.InterventionSettings", "SetNodeChance", "combat_start", 0.2f);
        foreach (string id in others)
            CallStatic("TonyDuty.InterventionSettings", "SetEventEnabled", id, true);
    }

    [Fact]
    public async Task Patch_log_records_versions_and_drains_once()
    {
        await WarmUp();

        Type log = ModType("TonyDuty.AuthorPatchLog");
        BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        log.GetMethod("Reset", flags)!.Invoke(null, null);
        MethodInfo add = log.GetMethod("Add", flags)!;
        MethodInfo take = log.GetMethod("TakeUnshownSummary", flags)!;

        string v0 = (string)add.Invoke(null, new object?[] { "火堆后门", "升级了一张牌" })!;
        string v1 = (string)add.Invoke(null, new object?[] { "无限修补", "结束本回合" })!;
        Assert.Equal("v0.1.0", v0);
        Assert.Equal("v0.1.1", v1);

        string first = (string)take.Invoke(null, null)!;
        Assert.Contains("火堆后门", first);
        Assert.Contains("无限修补", first);
        string second = (string)take.Invoke(null, null)!;
        Assert.Equal(string.Empty, second);
    }

    [Fact]
    public async Task Shop_and_removal_events_are_registered()
    {
        await WarmUp();

        Assert.NotNull(CallStatic("TonyDuty.TriggerPool", "Event", "shop_four"));
        Assert.NotNull(CallStatic("TonyDuty.TriggerPool", "Event", "remove_offline"));
        Assert.NotNull(CallStatic("TonyDuty.TriggerPool", "Event", "shop_open"));
        Assert.NotNull(CallStatic("TonyDuty.TriggerPool", "Event", "potion_sip"));
        Assert.NotNull(CallStatic("TonyDuty.TriggerPool", "Event", "potion_buy"));
    }

    [Fact]
    public async Task Shop_four_choices_respect_gold_and_stock()
    {
        await WarmUp();

        CallStatic("TonyDuty.ShopEvents", "ResetRun");
        var inventory = new MegaCrit.Sts2.Core.Entities.Merchant.MerchantInventory(Player);
        var options = ((System.Collections.IEnumerable)CallStatic(
            "TonyDuty.ShopEvents", "AvailableChoices", inventory, Player)!).Cast<string>().ToList();

        // 空店：只能「借你金币 / 向你借钱」类的项；有钱时能借，砍价和帮买都没有货。
        Assert.Contains("lend", options);
        Assert.Contains("borrow", options);
        Assert.DoesNotContain("buy", options);
        Assert.DoesNotContain("bargain", options);

        Assert.Equal(80m, CallStatic("TonyDuty.ShopEvents", "ApplyBargain", 100m));
    }

    [Fact]
    public async Task Removal_offline_takes_the_service_down()
    {
        await WarmUp();

        CallStatic("TonyDuty.ShopEvents", "ResetRun");
        var removal = new MegaCrit.Sts2.Core.Entities.Merchant.MerchantCardRemovalEntry(Player);
        var inventory = new MegaCrit.Sts2.Core.Entities.Merchant.MerchantInventory(
            Player,
            new List<MegaCrit.Sts2.Core.Entities.Merchant.MerchantCardEntry>(),
            new List<MegaCrit.Sts2.Core.Entities.Merchant.MerchantCardEntry>(),
            new List<MegaCrit.Sts2.Core.Entities.Merchant.MerchantRelicEntry>(),
            new List<MegaCrit.Sts2.Core.Entities.Merchant.MerchantPotionEntry>(),
            removal,
            new List<MegaCrit.Sts2.Core.Entities.Merchant.BlitzMerchantEntry>());

        Assert.True(removal.IsStocked);
        bool done = (bool)CallStatic("TonyDuty.ShopEvents", "DoRemovalOffline", inventory)!;
        Assert.True(done);
        Assert.False(removal.IsStocked);

        // 已经下线过一次的店不再重复动手。
        Assert.False((bool)CallStatic("TonyDuty.ShopEvents", "DoRemovalOffline", inventory)!);
    }

    [Fact]
    public async Task Card_reward_three_modes_and_visual_fx_exist()
    {
        await WarmUp();

        Type rewardEvents = ModType("TonyDuty.CardRewardEvents");
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        Assert.NotNull(rewardEvents.GetMethod("DoPickForYou", flags));
        Assert.NotNull(rewardEvents.GetMethod("DoAsk", flags));
        Assert.NotNull(rewardEvents.GetMethod("DoSabotage", flags));

        Type sprite = ModType("TonyDuty.TonySprite");
        Assert.NotNull(sprite.GetMethod("Fx", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.NotNull(sprite.GetField("FxPaths", BindingFlags.Static | BindingFlags.NonPublic));
    }

    [Fact]
    public async Task New_speech_keys_exist()
    {
        await WarmUp();

        Assembly asm = ModAssembly();
        Type speech = asm.GetType("TonyDuty.PetSpeech")!;
        Assert.NotNull(speech);
        MethodInfo getLine = speech.GetMethod("GetLine", BindingFlags.Public | BindingFlags.Static)!;
        foreach (string key in new[]
                 {
                     "backdoor_offer", "infinite_ask", "infinite_accepted", "infinite_defiant",
                     "patch_applied", "patch_declined", "tax_accepted", "tax_ask",
                     "block15_said", "loan_ask", "loan_accepted", "loan_declined", "loan_repay",
                     "time_elder_ask", "time_elder_accepted", "time_elder_declined", "time_elder_limit",
                     "bowlbug_boon", "find_ask", "find_no", "find_done",
                     "copy_ask", "copy_accepted", "copy_declined",
                     "bowlbug_armor", "hand_slot_said", "shuffle_ask", "shuffle_accepted",
                     "shuffle_declined", "hand_patch_accepted", "hand_patch_declined",
                     "number15_said", "map_coupon_said", "map_bonfire_said", "removal_offline"
                 })
        {
            object? line = null;
            bool threw = false;
            try { line = getLine.Invoke(null, new object?[] { key }); }
            catch { threw = true; }
            Assert.False(threw, "新台词键缺失：" + key);
            Assert.NotNull(line);
        }
    }
}
