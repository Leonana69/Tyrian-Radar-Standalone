using Il2CppInterop.Runtime;
using System;
using UnityEngine;
using UnityEngine.UI;
using GroundPoint = System.Numerics.Vector2;
using Object = UnityEngine.Object;

namespace Radar
{
    /// <summary>Draw all visible fields in one UI mesh, underneath the blips.</summary>
    internal sealed class PolygonGraphic
    {
        private readonly CanvasRenderer _renderer;
        private readonly Mesh _mesh = new Mesh();
        private readonly VertexHelper _vertices = new VertexHelper();
        private bool _visible;

        public PolygonGraphic()
        {
            var obj = new GameObject("RadarMinefields", Il2CppType.Of<RectTransform>(), Il2CppType.Of<CanvasRenderer>());
            var rect = obj.GetComponent<RectTransform>();
            rect.SetParent(RadarHudLayout.BorderTransform, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = RadarHudLayout.BorderTransform.sizeDelta;
            _renderer = obj.GetComponent<CanvasRenderer>();
            _mesh.MarkDynamic();
        }

        public void Add(ReadOnlySpan<GroundPoint> points, Color color)
        {
            // The contact layer handles overlay heading. Compass mode needs the same offset as blips.
            float sin = MathF.Sin(RadarHudLayout.CompassOffset);
            float cos = MathF.Cos(RadarHudLayout.CompassOffset);
            int first = _vertices.currentVertCount;
            GroundPoint center = GroundPoint.Zero;
            foreach (var point in points) center += point;
            AddVertex(center / points.Length);

            for (int i = 0; i < points.Length; i++)
            {
                GroundPoint a = points[i];
                GroundPoint b = points[(i + 1) % points.Length];
                // Distance scaling bends long straight edges. Sample them before projection.
                int steps = Math.Max(1, (int)MathF.Ceiling(GroundPoint.Distance(a, b) * 8 / Target.OuterRange));
                for (int j = 0; j < steps; j++)
                    AddVertex(GroundPoint.Lerp(a, b, (float)j / steps));
            }

            int last = _vertices.currentVertCount - 1;
            for (int i = first + 1; i <= last; i++)
                _vertices.AddTriangle(first, i, i == last ? first + 1 : i + 1);

            void AddVertex(GroundPoint point)
            {
                float distance = point.Length();
                float scale = distance > 0 ? RadarHudLayout.FaceRadius * Target.RangeToRadarFactor(distance) / distance : 0;
                var position = new Vector3(point.X * cos - point.Y * sin, point.X * sin + point.Y * cos, 0);
                _vertices.AddVert(position * scale, color, Vector4.zero);
            }
        }

        public void Draw()
        {
            if (_vertices.currentVertCount == 0)
            {
                if (_visible) _renderer.Clear();
                _visible = false;
                return;
            }

            // Submit directly so drawing does not depend on which Graphic.OnPopulateMesh overload IL2CPP invokes.
            _vertices.FillMesh(_mesh);
            _vertices.Clear();
            if (!_visible) _renderer.SetMaterial(Graphic.defaultGraphicMaterial, Texture2D.whiteTexture);
            _renderer.SetMesh(_mesh);
            _visible = true;
        }

        public void Destroy()
        {
            Object.Destroy(_renderer.gameObject);
            Object.Destroy(_mesh);
            _vertices.Dispose();
        }
    }
}
