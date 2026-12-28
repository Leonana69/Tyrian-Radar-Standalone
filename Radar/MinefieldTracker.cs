using EFT;
using EFT.Interactive;
using Il2CppInterop.Runtime;
using System.Collections.Generic;
using UnityEngine;
using GroundPoint = System.Numerics.Vector2;

namespace Radar
{
    /// <summary>
    /// Draws individual mines as blips and each minefield's footprint as a shaded region.
    /// </summary>
    internal sealed class MinefieldTracker
    {
        private const float FadeBand = 20f;
        private readonly GameWorld _gameWorld;
        private readonly List<BlipOther> _blips = new List<BlipOther>();
        private readonly List<RadarRegion> _regions = new List<RadarRegion>();
        private PolygonGraphic? _overlay;
        private float? _retryAt;
        private bool _loggedVisibleField;

        public MinefieldTracker(GameWorld gameWorld)
        {
            _gameWorld = gameWorld;
        }

        public void Rebuild()
        {
            Clear();

            if (!RadarConfig.MinefieldEnabled.Value)
                return;

            if (_gameWorld.MineManager?.Mines is { } mines)
            {
                foreach (var mine in mines)
                {
                    if (mine != null)
                        _blips.Add(new BlipOther(mine.GetInstanceID().ToString(), mine.transform, BlipKind.Mine));
                }
            }

            FindFields();
            if (_regions.Count == 0) _retryAt = Time.unscaledTime + 3f;
        }

        private void FindFields()
        {
            var zones = _gameWorld.BorderZones;
            if (zones != null)
            {
                foreach (var zone in zones)
                    if (zone != null && zone.TryCast<Minefield>() is { } field)
                        AddField(field);
            }

            // Some raids initialize the HUD before GameWorld has registered its border zones.
            bool useScene = _regions.Count == 0;
            if (useScene)
            {
                foreach (var obj in UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Minefield>(), FindObjectsSortMode.None))
                    if (obj != null) AddField(obj.Cast<Minefield>());
            }

            if (_regions.Count > 0) _overlay = new PolygonGraphic();
            RadarPlugin.Logger.LogInfo($"Minefields: {_regions.Count} regions, {_blips.Count} individual mines, " +
                $"{zones?.Length ?? 0} border zones, scene fallback: {useScene}.");
        }

        private void AddField(Minefield field)
        {
            var corners = BuildCorners(field);
            if (corners != null) _regions.Add(new RadarRegion(corners));
            else RadarPlugin.Logger.LogWarning($"Skipped minefield with invalid bounds: {field.name}");
        }

        public void Clear()
        {
            _retryAt = null;
            _loggedVisibleField = false;
            _overlay?.Destroy();
            _overlay = null;

            foreach (BlipOther blip in _blips)
                blip.DestroyBlip();

            _regions.Clear();
            _blips.Clear();
        }

        public void Render()
        {
            if (_retryAt is float retryAt && Time.unscaledTime >= retryAt)
            {
                _retryAt = null;
                FindFields();
            }

            foreach (BlipOther blip in _blips)
                blip.Update();

            if (_overlay == null) return;
            Vector3 position = Target.PlayerTransform.position;
            var player = new GroundPoint(position.x, position.z);
            float range = Target.OuterRange;
            float nearest = float.PositiveInfinity;
            foreach (RadarRegion region in _regions)
            {
                var points = region.VisibleFootprint(player, range, out float distance);
                if (points.IsEmpty) continue;

                Color color = RadarConfig.MinefieldColor.Value;
                nearest = Mathf.Min(nearest, distance);
                float t = Mathf.Clamp01((range - distance) / FadeBand);
                color.a *= t * t * (3f - 2f * t);
                _overlay.Add(points, color);
            }
            _overlay.Draw();
            if (!_loggedVisibleField && nearest < range)
            {
                _loggedVisibleField = true;
                RadarPlugin.Logger.LogInfo($"Minefield mesh submitted. Nearest field {nearest:F1} m, radar range {range:F0} m.");
            }
        }

        /// <summary>
        /// Projects a zone's local box onto the ground plane as four world-space corners.
        /// </summary>
        /// <remarks>
        /// _extents is the half-size of the zone box; _triggerZoneSettings holds a per-edge inset in
        /// world units - x/y trim the +X/-X edges, z/w trim the +Z/-Z edges - which is what makes the
        /// lethal area smaller than the collider.
        /// </remarks>
        private static GroundPoint[]? BuildCorners(BorderZone zone)
        {
            var triggerZoneSettings = zone._triggerZoneSettings;
            var extents = zone._extents;

            Transform transform = zone.transform;
            Vector3 scale = transform.lossyScale;
            if (scale.x == 0 || scale.z == 0) return null;

            float minX = -extents.x + triggerZoneSettings.y / Mathf.Abs(scale.x);
            float maxX = extents.x - triggerZoneSettings.x / Mathf.Abs(scale.x);
            float minZ = -extents.z + triggerZoneSettings.w / Mathf.Abs(scale.z);
            float maxZ = extents.z - triggerZoneSettings.z / Mathf.Abs(scale.z);

            if (minX >= maxX || minZ >= maxZ) return null;
            return new[]
            {
                Corner(minX, minZ), Corner(minX, maxZ),
                Corner(maxX, maxZ), Corner(maxX, minZ),
            };

            GroundPoint Corner(float x, float z)
            {
                Vector3 world = transform.TransformPoint(new Vector3(x, 0, z));
                return new GroundPoint(world.x, world.z);
            }
        }
    }
}
