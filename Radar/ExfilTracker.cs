using EFT;
using EFT.Interactive;
using System.Collections.Generic;
using UnityEngine;

namespace Radar
{
    /// <summary>
    /// Pins the extracts available to this player, plus every transit, to the rim of the radar.
    /// </summary>
    internal sealed class ExfilTracker
    {
        private const float LabelHalfAngle = 5f;
        private readonly Player _player;
        private readonly RadarHudLayout _layout;
        private readonly List<(BlipOther Blip, string? Name)> _blips = new();

        public ExfilTracker(Player player, RadarHudLayout layout)
        {
            _player = player;
            _layout = layout;
        }

        public void Rebuild()
        {
            Clear();

            if (!RadarConfig.ExfilEnabled.Value)
                return;

            foreach (ExfiltrationPoint point in LocationScene.GetAllObjects<ExfiltrationPoint>())
            {
                // Extracts are side and spawn specific; only show the ones this player can actually use.
                if (!point.InfiltrationMatch(_player))
                    continue;

                RadarPlugin.Logger.LogDebug($"Exfil {point.Settings.Name} ({point.Status}) at {point.transform.position}");
                var blip = new BlipOther(point.Id, point.transform, BlipKind.Exfil);
                _blips.Add((blip, ExtractionName(point.Settings.Name)));
            }

            foreach (TransitPoint transit in LocationScene.GetAllObjects<TransitPoint>())
            {
                RadarPlugin.Logger.LogDebug($"Transit {transit.name} (enabled: {transit.Enabled}) at {transit.transform.position}");
                _blips.Add((new BlipOther(transit.name, transit.transform, BlipKind.Transit), null));
            }
        }

        private static string? ExtractionName(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;

            try
            {
                string name = LocalizationExtensions.Localized(key, EStringCase.None);
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            catch (System.Exception e)
            {
                RadarPlugin.Logger.LogWarning($"Could not localize extraction {key}: {e.Message}");
            }
            return key;
        }

        public void Clear()
        {
            _layout.SetExtractionName(null);
            foreach (var (blip, _) in _blips)
                blip.DestroyBlip();

            _blips.Clear();
        }

        public void Render()
        {
            string? selected = null;
            float bestAngle = LabelHalfAngle;
            float bestDistance = float.PositiveInfinity;
            float radius = 0f;
            foreach (var (blip, name) in _blips)
            {
                blip.Update();
                if (name == null || blip.Projection is not { } projection) continue;

                // The compass offset is already included in the projected bearing.
                float angle = Mathf.Abs(Mathf.DeltaAngle(RadarHudLayout.HeadingDegrees, projection.Bearing * Mathf.Rad2Deg));
                if (angle > bestAngle || (angle == bestAngle && blip.SqrPlanarDistance >= bestDistance)) continue;

                selected = name;
                bestAngle = angle;
                bestDistance = blip.SqrPlanarDistance;
                radius = projection.Radius;
            }
            _layout.SetExtractionName(selected, radius);
        }
    }
}
