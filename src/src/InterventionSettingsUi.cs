using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;

namespace TonyDuty;

/// <summary>设置页追加「东尼值班 · 时机节点」和「东尼值班 · 事件池」两段。</summary>
internal static class InterventionSettingsUi
{
    private const string NodeSectionName = "TonyDutyTriggerNodes";
    private const string EventSectionName = "TonyDutyTriggerEvents";

    [HarmonyPatch(typeof(NSettingsPanel), nameof(NSettingsPanel._Ready))]
    private static class AddBridgeSection
    {
        private static void Postfix(NSettingsPanel __instance)
        {
            try
            {
                VBoxContainer? content = __instance.GetNodeOrNull<VBoxContainer>("VBoxContainer");
                if (content is null || content.HasNode(NodeSectionName)) return;

                var nodeSection = new VBoxContainer { Name = NodeSectionName };
                nodeSection.AddChild(new Label { Text = "东尼值班 · 时机节点（勾选开关，滑条调该节点触发概率）" });
                foreach (TriggerPool.NodeDef def in TriggerPool.Nodes)
                {
                    string id = def.Id;
                    var row = new HBoxContainer();
                    var toggle = new CheckBox
                    {
                        Text = def.Label,
                        ButtonPressed = InterventionSettings.NodeEnabled(id),
                        CustomMinimumSize = new Vector2(280f, 0f)
                    };
                    var slider = new HSlider
                    {
                        MinValue = 0, MaxValue = 100, Step = 5,
                        Value = InterventionSettings.NodeChance(id) * 100f,
                        CustomMinimumSize = new Vector2(220f, 0f)
                    };
                    var valueLabel = new Label { Text = ((int)Math.Round(slider.Value)) + "%" };
                    toggle.Toggled += on => { try { InterventionSettings.SetNodeEnabled(id, on); } catch { } };
                    slider.ValueChanged += v =>
                    {
                        try
                        {
                            InterventionSettings.SetNodeChance(id, (float)v / 100f);
                            valueLabel.Text = ((int)Math.Round(v)) + "%";
                        }
                        catch { }
                    };
                    row.AddChild(toggle);
                    row.AddChild(slider);
                    row.AddChild(valueLabel);
                    nodeSection.AddChild(row);
                }
                content.AddChild(nodeSection);

                var eventSection = new VBoxContainer { Name = EventSectionName };
                eventSection.AddChild(new Label { Text = "东尼值班 · 事件池（勾选开关；稀有度决定被抽中的权重）" });
                foreach (TriggerPool.EventDef def in TriggerPool.Events)
                {
                    string id = def.Id;
                    string rarity = def.Rarity switch
                    {
                        EventRarity.Common => "普通",
                        EventRarity.Rare => "稀有",
                        _ => "史诗"
                    };
                    string nodes = def.Conditional ? "条件事件" : string.Join("/", def.Nodes);
                    var row = new HBoxContainer();
                    var toggle = new CheckBox
                    {
                        Text = def.Label + "（" + rarity + "，" + nodes + "）",
                        ButtonPressed = InterventionSettings.EventEnabled(id),
                        CustomMinimumSize = new Vector2(420f, 0f)
                    };
                    toggle.Toggled += on => { try { InterventionSettings.SetEventEnabled(id, on); } catch { } };
                    row.AddChild(toggle);

                    if (def.Conditional)
                    {
                        var slider = new HSlider
                        {
                            MinValue = 0, MaxValue = 100, Step = 5,
                            Value = InterventionSettings.EventChance(id) * 100f,
                            CustomMinimumSize = new Vector2(160f, 0f)
                        };
                        var valueLabel = new Label { Text = ((int)Math.Round(slider.Value)) + "%" };
                        slider.ValueChanged += v =>
                        {
                            try
                            {
                                InterventionSettings.SetEventChance(id, (float)v / 100f);
                                valueLabel.Text = ((int)Math.Round(v)) + "%";
                            }
                            catch { }
                        };
                        row.AddChild(slider);
                        row.AddChild(valueLabel);
                    }
                    eventSection.AddChild(row);
                }
                content.AddChild(eventSection);
            }
            catch (Exception error)
            {
                GD.PushWarning("[TonyDuty] Could not add trigger settings section: " + error.Message);
            }
        }
    }
}
