using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using Radar.Patches;

namespace Radar
{
    [BepInPlugin(PluginMetadata.Guid, PluginMetadata.Name, PluginMetadata.Version)]
    [BepInDependency("com.sptushonka.core", "5.0.1")]
    public class RadarPlugin : BasePlugin
    {
        internal static RadarPlugin Instance { get; private set; } = null!;
        internal static ManualLogSource Logger => Instance.Log;

        public override void Load()
        {
            Instance = this;
            RadarConfig.Bind(Config);

            ClassInjector.RegisterTypeInIl2Cpp<HaloRadar>();
            ClassInjector.RegisterTypeInIl2Cpp<InRaidRadarManager>();

            new GameStartPatch().Enable();
            new PlayerOnMakingShotPatch().Enable();
            Log.LogInfo("Radar plugin enabled.");
        }
    }
}
