using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;

namespace TonyDuty;

/// <summary>
/// 把 TonyModConfig 注册到 BaseLib 的模组配置面板。BaseLib 是可选的：没装就整段跳过，
/// TonySettings 仍然按默认值 / settings.json 生效。这里全部走反射，所以 BaseLib 的强类型依赖只在 TonyModConfig。
/// </summary>
internal static class TonyConfigBootstrap
{
    internal static bool Registered { get; private set; }

    internal static void TryRegister()
    {
        try
        {
            Assembly? baseLib = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a =>
                string.Equals(a.GetName().Name, "BaseLib", StringComparison.OrdinalIgnoreCase));
            if (baseLib is null)
            {
                GD.Print("[TonyDuty] BaseLib not loaded; BaseLib config page skipped (built-in settings stay active).");
                return;
            }

            Type? registry = baseLib.GetType("BaseLib.Config.ModConfigRegistry");
            Type? baseConfig = baseLib.GetType("BaseLib.Config.ModConfig");
            MethodInfo? register = registry?.GetMethod("Register", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(string), baseConfig! }, null);
            if (registry is null || baseConfig is null || register is null)
            {
                GD.PushWarning("[TonyDuty] BaseLib config registry not found; BaseLib config page skipped.");
                return;
            }

            object config = CreateModConfig();
            register.Invoke(null, new[] { (object)Main.Id, config });
            Registered = true;
            GD.Print("[TonyDuty] BaseLib config page registered.");
        }
        catch (Exception error)
        {
            GD.PushWarning("[TonyDuty] BaseLib config registration skipped: " + error.GetType().Name + ": " + error.Message);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object CreateModConfig() => new TonyModConfig();
}
