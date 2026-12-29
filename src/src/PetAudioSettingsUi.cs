using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;
using MegaCrit.Sts2.addons.mega_text;

namespace TonyDuty;

// Reuse the game's sound-setting row, slider, focus reticle and navigation.
// Only our marked copy bypasses NSfxVolumeSlider's global SFX callbacks.
internal static class PetAudioSettingsUi
{
    internal const string RowName = "TonyDutyVolume";
    private const string SliderMarker = "tony_duty_volume";

    private static IEnumerable<Node> Walk(Node root)
    {
        yield return root;
        foreach (Node child in root.GetChildren())
            foreach (Node item in Walk(child)) yield return item;
    }

    [HarmonyPatch(typeof(NSettingsPanel), nameof(NSettingsPanel._Ready))]
    private static class AddSoundRow
    {
        private static void Prefix(NSettingsPanel __instance)
        {
            Control? copy = null;
            try
            {
                VBoxContainer? content = __instance.GetNodeOrNull<VBoxContainer>("VBoxContainer");
                Control? source = content?.GetNodeOrNull<Control>("SfxVolume");
                if (source is null || content!.HasNode(RowName)) return;
                // Do not copy existing connections to the global SFX slider.
                copy = (Control)source.Duplicate((int)Node.DuplicateFlags.Scripts);
                copy.Name = RowName;
                copy.UniqueNameInOwner = false;
                NSfxVolumeSlider slider = Walk(copy).OfType<NSfxVolumeSlider>().Single();
                slider.UniqueNameInOwner = false;
                slider.SetMeta(SliderMarker, true);
                // Duplicate without scene instantiation deliberately drops owners;
                // restore this native slider's private %Handle lookup scope.
                NSlider range = slider.GetNode<NSlider>("Slider");
                Control handle = range.GetNode<Control>("Handle");
                handle.Owner = range;
                handle.UniqueNameInOwner = true;
                copy.GetNode<MegaRichTextLabel>("Label").Text = "东尼值班音量";
                content.AddChild(copy);
                content.MoveChild(copy, source.GetIndex() + 1);
            }
            catch (Exception error)
            {
                if (GodotObject.IsInstanceValid(copy))
                {
                    copy!.GetParent()?.RemoveChild(copy);
                    copy.Free();
                }
                GD.PushWarning("[TonyDuty] Could not add pet volume setting: " + error.Message);
            }
        }
    }

    [HarmonyPatch(typeof(NSfxVolumeSlider), nameof(NSfxVolumeSlider._Ready))]
    private static class BindPetSlider
    {
        private static bool Prefix(NSfxVolumeSlider __instance)
        {
            if (!__instance.HasMeta(SliderMarker)) return true;
            try
            {
                AccessTools.Method(typeof(NSettingsSlider), "ConnectSignals").Invoke(__instance, null);
                NSlider slider = __instance.GetNode<NSlider>("Slider");
                slider.SetValueWithoutAnimation(PetAudioSettings.Volume * 100f);
                __instance.GetNode<MegaLabel>("SliderValue").SetTextAutoSize($"{slider.Value:0}%");
                slider.ValueChanged += value => PetAudioSettings.SetVolume((float)value / 100f);
                // The settings screen is cached when closed. Keep copies in sync
                // when shown, without generating redundant writes or SFX callbacks.
                __instance.VisibilityChanged += () =>
                {
                    if (__instance.IsVisibleInTree())
                        slider.SetValueWithoutAnimation(PetAudioSettings.Volume * 100f);
                };
            }
            catch (Exception error)
            {
                __instance.MouseFilter = Control.MouseFilterEnum.Ignore;
                __instance.FocusMode = Control.FocusModeEnum.None;
                GD.PushWarning("[TonyDuty] Pet volume slider unavailable: " + error.Message);
            }
            return false;
        }
    }
}
