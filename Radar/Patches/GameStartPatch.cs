using EFT;
using SPTushonka.Reflection.Patching;
using System.Reflection;

namespace Radar.Patches
{
    /// <summary>Installs the radar once a raid actually starts.</summary>
    public class GameStartPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(GameWorld).GetMethod(nameof(GameWorld.OnGameStarted), System.Type.EmptyTypes)!;

        [PatchPostfix]
        private static void Postfix(GameWorld __instance)
        {
            if (__instance.GetComponent(typeof(InRaidRadarManager)) != null)
                return;

            RadarPlugin.Logger.LogInfo("Game started, loading radar hud");
            __instance.gameObject.AddComponent(typeof(InRaidRadarManager));
        }
    }
}
