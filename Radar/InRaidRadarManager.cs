using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP.Configuration;
using EFT;
using EFT.CameraControl;
using Il2CppInterop.Runtime.Attributes;
using System;
using UnityEngine;

namespace Radar
{
    /// <summary>Lives on the GameWorld, independently of the HUD and the camera's lifetime.</summary>
    public class InRaidRadarManager : MonoBehaviour
    {
        public InRaidRadarManager(IntPtr pointer) : base(pointer) { }

        private GameWorld _world = null!;
        private GameObject? _radarObject;
        private HaloRadar? _radar;
        private float _nextCameraCheck;

        internal static HaloRadar? LiveRadar { get; private set; }

        private void Awake()
        {
            _world = GetComponent<GameWorld>();
        }

        private void OnEnable()
        {
            RadarConfig.Enabled.SettingChanged += OnRadarEnableChanged;
            UpdateRadarStatus();
        }

        private void OnDisable()
        {
            RadarConfig.Enabled.SettingChanged -= OnRadarEnableChanged;
            if (_radarObject != null)
                _radarObject.SetActive(false);
            if (LiveRadar == _radar)
                LiveRadar = null;
        }

        private void OnDestroy()
        {
            if (_radarObject != null)
                Destroy(_radarObject);
        }

        private void Update()
        {
            ToggleOnKeyPress(RadarConfig.ToggleRadarKey, RadarConfig.Enabled);
            ToggleOnKeyPress(RadarConfig.ToggleCorpseKey, RadarConfig.CorpseEnabled);
            ToggleOnKeyPress(RadarConfig.ToggleLootKey, RadarConfig.LootEnabled);

            if (_radarObject != null || !RadarConfig.Enabled.Value || Time.unscaledTime < _nextCameraCheck)
                return;

            _nextCameraCheck = Time.unscaledTime + 0.5f;
            if (_world == null || _world.MainPlayer == null)
                return;

            var camera = CameraManager.Instance?.Camera;
            if (camera == null)
                return;

            try
            {
                AssetFileManager.Load();
                _radarObject = RadarHudLayout.CreateRoot(camera.gameObject);
                _radar = _radarObject.AddComponent(typeof(HaloRadar)).Cast<HaloRadar>();
                _radar.Initialize(_world, camera.gameObject);
                UpdateRadarStatus();
            }
            catch (Exception e)
            {
                RadarPlugin.Logger.LogError($"Unable to initialize the radar HUD: {e}");
                Destroy(this);
            }
        }

        [HideFromIl2Cpp]
        private void OnRadarEnableChanged(object? sender, EventArgs e) => UpdateRadarStatus();

        private void UpdateRadarStatus()
        {
            if (_radarObject == null) return;

            _radarObject.SetActive(RadarConfig.Enabled.Value);
            LiveRadar = RadarConfig.Enabled.Value ? _radar : null;
        }

        [HideFromIl2Cpp]
        private static void ToggleOnKeyPress(ConfigEntry<KeyboardShortcut> shortcut, ConfigEntry<bool> setting)
        {
            if (shortcut.Value.IsDown())
                setting.Value = !setting.Value;
        }
    }
}
