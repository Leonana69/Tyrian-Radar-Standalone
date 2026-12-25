using BepInEx.Configuration;
using EFT;
using Il2CppInterop.Runtime.Attributes;
using SPTushonka.Reflection.Il2Cpp;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Radar
{
    /// <summary>
    /// Drives the radar: owns the HUD layout, the trackers and the per-frame update loop.
    /// Attached to the HUD by <see cref="InRaidRadarManager"/>.
    /// </summary>
    public class HaloRadar : MonoBehaviour
    {
        public HaloRadar(System.IntPtr pointer) : base(pointer) { }

        /// <summary>Fire Mode sweeps players far more often, so muzzle flashes register promptly.</summary>
        private const float FireModeScanInterval = 0.1f;

        /// <summary>Slowest the pulse sweep may run, in seconds per revolution.</summary>
        private const float MinPulseInterval = 1f;

        private readonly Dictionary<string, BlipPlayer> _players = new Dictionary<string, BlipPlayer>();

        private GameWorld _gameWorld = null!;
        private Player _player = null!;
        private RadarHudLayout _layout = null!;
        private LootTracker _loot = null!;
        private MinefieldTracker _minefield = null!;
        private ExfilTracker _exfil = null!;

        private bool _ready;
        private Coroutine? _pulseCoroutine;
        private float _pulseInterval = MinPulseInterval;
        private float _lastPlayerScanTime;

        public void UpdateFireTime(string profileId)
        {
            if (_players.TryGetValue(profileId, out var blip))
                blip.UpdateLastFireTime(Time.time);
        }

        // The manager creates the HUD inactive so all trackers exist before OnEnable runs.
        [HideFromIl2Cpp]
        internal void Initialize(GameWorld world, GameObject camera)
        {
            _gameWorld = world;
            _player = world.MainPlayer;
            _layout = new RadarHudLayout(transform, camera);
            _loot = new LootTracker(_gameWorld, _player);
            _minefield = new MinefieldTracker(_gameWorld);
            _exfil = new ExfilTracker(_player);

            RadarRegion.FillColor = RadarConfig.MinefieldColor.Value;

            _ready = true;
            RadarPlugin.Logger.LogInfo("Radar loaded");
        }

        private void OnEnable()
        {
            if (!_ready) return;

            InitRadar();
            RadarPlugin.Instance.Config.SettingChanged += OnSettingChanged;
            ApplyAllSettings();
        }

        private void OnDisable()
        {
            if (!_ready) return;

            RadarPlugin.Instance.Config.SettingChanged -= OnSettingChanged;
            StopPulse();
            _loot.Clear();
        }

        private void Update()
        {
            if (!_ready || _player == null) return;

            if (!RadarConfig.CompassEnabled.Value)
                _layout.UpdateBorderRotation();

            _loot.Tick();
            Render(positionUpdate: ScanPlayers());

            if (RadarConfig.CompassEnabled.Value)
                _layout.TickCompass();
        }

        // --- Radar state -------------------------------------------------------------------------

        private void InitRadar()
        {
            _layout.Apply();

            if (RadarConfig.LootEnabled.Value)
                _loot.Rebuild();

            _minefield.Rebuild();
            _exfil.Rebuild();
        }

        /// <summary>
        /// Registers any players that have appeared since the last sweep.
        /// </summary>
        /// <returns>False when the sweep was throttled, meaning blips should hold their position.</returns>
        private bool ScanPlayers()
        {
            float interval = RadarConfig.FireModeEnabled.Value
                ? FireModeScanInterval
                : RadarConfig.ScanInterval.Value;

            if (Time.time - _lastPlayerScanTime < interval)
                return false;

            _lastPlayerScanTime = Time.time;

            // Everyone is already tracked apart from us, so there is nothing to register.
            if (_gameWorld._allPlayersEverExistedByProfileId.Count == _players.Count + 1)
                return true;

            foreach (Player player in _gameWorld.AllPlayersEverExisted)
            {
                if (player == null || player == _player)
                    continue;

                if (!_players.ContainsKey(player.ProfileId))
                    _players[player.ProfileId] = new BlipPlayer(player);
            }

            return true;
        }

        private void Render(bool positionUpdate)
        {
            Target.SetPlayerTransform(_player.Transform);
            Target.SetRadarRange(RadarConfig.InnerRange.Value, RadarConfig.OuterRange.Value);
            RadarRegion.SetPlayerPosition(_player.Transform.position);

            foreach (BlipPlayer blip in _players.Values)
                blip.Update(positionUpdate);

            _loot.Render();
            _minefield.Render();
            _exfil.Render();
        }

        // --- Settings ----------------------------------------------------------------------------

        /// <summary>Pushes every setting into the HUD, for start-up and after a mode switch.</summary>
        private void ApplyAllSettings()
        {
            _pulseInterval = Mathf.Max(MinPulseInterval, RadarConfig.ScanInterval.Value);
            TogglePulse(RadarConfig.PulseEnabled.Value);
            _layout.ApplyPosition();
            _layout.ApplyScale();
        }

        [HideFromIl2Cpp]
        private void OnSettingChanged(object? sender, SettingChangedEventArgs e)
        {
            // The HUD is torn down while the radar is toggled off; nothing to push settings into.
            if (!gameObject.activeInHierarchy) return;

            _pulseInterval = Mathf.Max(MinPulseInterval, RadarConfig.ScanInterval.Value);

            ConfigEntryBase changed = e.ChangedSetting;

            if (changed == RadarConfig.PulseEnabled)
                TogglePulse(RadarConfig.PulseEnabled.Value);
            else if (changed == RadarConfig.BackgroundColor)
                _layout.SetBackgroundColor(RadarConfig.BackgroundColor.Value);
            else if (changed == RadarConfig.CompassEnabled)
                InitRadar();
            else if (changed == RadarConfig.MinefieldEnabled)
                _minefield.Rebuild();
            else if (changed == RadarConfig.ExfilEnabled)
                _exfil.Rebuild();
            else if (changed == RadarConfig.MinefieldColor)
                RadarRegion.FillColor = RadarConfig.MinefieldColor.Value;
            else if (changed == RadarConfig.LootEnabled || changed == RadarConfig.WishlistLootEnabled ||
                     changed == RadarConfig.LootValuePerSlot || changed == RadarConfig.LootThreshold)
                RefreshLoot();
            else if (changed == RadarConfig.OffsetX || changed == RadarConfig.OffsetY)
                _layout.ApplyPosition();
            else if (changed == RadarConfig.HudSize)
                _layout.ApplyScale();
        }

        private void RefreshLoot()
        {
            if (RadarConfig.LootEnabled.Value)
                _loot.Rebuild();
            else
                _loot.Clear();
        }

        // --- Pulse animation ---------------------------------------------------------------------

        private void TogglePulse(bool enable)
        {
            StopPulse();

            if (enable)
                _pulseCoroutine = StartCoroutine(PulseCoroutine().ToIl2Cpp());

            _layout.SetPulseVisible(enable);
        }

        private void StopPulse()
        {
            if (_pulseCoroutine == null) return;

            StopCoroutine(_pulseCoroutine);
            _pulseCoroutine = null;
        }

        [HideFromIl2Cpp]
        private IEnumerator PulseCoroutine()
        {
            while (true)
            {
                // One revolution per pulse interval, sweeping backwards from 360 to 0 degrees.
                float t = 0f;
                while (t < 1.0f)
                {
                    t += Time.deltaTime / _pulseInterval;
                    _layout.SetPulseAngle((1f - t) * 360f);
                    yield return null;
                }
            }
        }
    }
}
