using System;
using System.Numerics;

namespace Radar
{
    /// <summary>Convex minefield footprint in world X/Z coordinates.</summary>
    internal sealed class RadarRegion
    {
        private const int Steps = 48;
        private static readonly Vector2[] UnitCircle = CreateCircle();
        private readonly Vector2[] _corners;
        private readonly Vector2[] _normals = new Vector2[4];

        // Clipping a convex polygon against one line can add at most one vertex.
        private readonly Vector2[] _a = new Vector2[Steps + 4];
        private readonly Vector2[] _b = new Vector2[Steps + 4];

        public RadarRegion(Vector2[] corners)
        {
            _corners = corners;
            Vector2 center = (corners[0] + corners[2]) * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                Vector2 edge = corners[(i + 1) % 4] - corners[i];
                Vector2 normal = Vector2.Normalize(new Vector2(-edge.Y, edge.X));
                _normals[i] = Vector2.Dot(center - corners[i], normal) < 0 ? -normal : normal;
            }
        }

        private static Vector2[] CreateCircle()
        {
            var points = new Vector2[Steps];
            for (int i = 0; i < Steps; i++)
            {
                float angle = i * MathF.Tau / Steps;
                points[i] = new Vector2(MathF.Sin(angle), MathF.Cos(angle));
            }
            return points;
        }

        /// <summary>Clip the radar disk against the four sides, returning player-relative metres.</summary>
        public ReadOnlySpan<Vector2> VisibleFootprint(Vector2 player, float range, out float distance)
        {
            // A long field can touch the player while its centre and all four corners are off radar.
            float nearestSquared = float.PositiveInfinity;
            bool inside = true;
            for (int i = 0; i < 4; i++)
            {
                Vector2 offset = player - _corners[i];
                if (Vector2.Dot(offset, _normals[i]) >= 0) continue;
                inside = false;
                Vector2 edge = _corners[(i + 1) % 4] - _corners[i];
                float t = Math.Clamp(Vector2.Dot(offset, edge) / edge.LengthSquared(), 0f, 1f);
                nearestSquared = MathF.Min(nearestSquared, (offset - edge * t).LengthSquared());
            }

            distance = inside ? 0 : MathF.Sqrt(nearestSquared);
            if (distance >= range) return default;

            var input = _a;
            var output = _b;
            int count = Steps;
            for (int i = 0; i < count; i++)
                input[i] = UnitCircle[i] * range;

            for (int i = 0; i < 4; i++)
            {
                Vector2 origin = _corners[i] - player;
                Vector2 normal = _normals[i];
                int written = 0;
                Vector2 previous = input[count - 1];
                float from = Vector2.Dot(previous - origin, normal);
                for (int j = 0; j < count; j++)
                {
                    Vector2 current = input[j];
                    float to = Vector2.Dot(current - origin, normal);
                    if ((from < 0 && to > 0) || (from > 0 && to < 0))
                        output[written++] = Vector2.Lerp(previous, current, from / (from - to));
                    if (to >= 0) output[written++] = current;
                    previous = current;
                    from = to;
                }
                if (written < 3) return default;
                count = written;
                (input, output) = (output, input);
            }
            return input.AsSpan(0, count);
        }
    }
}
