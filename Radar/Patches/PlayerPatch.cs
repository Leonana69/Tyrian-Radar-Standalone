using EFT;
using SPTushonka.Reflection.Patching;
using System.Reflection;

namespace Radar.Patches
{
    /// <summary>
    /// Lights a contact up when it fires, which is what Fire Mode displays instead of live positions.
    /// </summary>
    internal class PlayerOnMakingShotPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(Player).GetMethod(nameof(Player.OnMakingShot), BindingFlags.Public | BindingFlags.Instance)!;

        [PatchPostfix]
        private static void PostFix(Player __instance)
        {
            if (__instance == null)
                return;

            InRaidRadarManager.LiveRadar?.UpdateFireTime(__instance.ProfileId);
        }
    }
}
