using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace Radar
{
    /// <summary>
    /// Owns the radar HUD's transform hierarchy and the two ways it can be displayed: as a screen
    /// overlay, or projected onto the in-game compass glass.
    /// </summary>
    /// <remarks>
    /// Hierarchy: FPS Camera (or compass glass) -&gt; HUD root -&gt; Radar -&gt; RadarBorder.
    /// </remarks>
    internal sealed class RadarHudLayout
    {
        private const string CompassGlassName = "compas_glass_LOD0";

        // Both instrument faces use a 510-unit coordinate system. Reserve the rim for bearings.
        private const float LayerScale = 0.712037f;
        private const float Diameter = 510f;
        private const float InstrumentRadius = 206f;

        /// <summary>World scale that fits the radar onto the compass face.</summary>
        private const float CompassScale = 0.000123f;

        /// <summary>
        /// The rotating radar face. Blips and regions parent themselves to it, so it is exposed
        /// statically - there is only ever one radar HUD.
        /// </summary>
        public static RectTransform BorderTransform { get; private set; } = null!;

        public static bool IsClassic => RadarConfig.Style.Value == RadarStyle.Classic;
        public static float FaceRadius => IsClassic ? Diameter * LayerScale * 0.68f : InstrumentRadius;

        private readonly Image _pointer;
        private readonly Image[] _directions = new Image[4];
        private readonly Image[] _range = new Image[5];
        public static float HeadingDegrees { get; private set; }
        public static float CompassOffset { get; private set; }

        private readonly float _northBearing;
        private readonly Transform _hudRoot;
        private readonly GameObject _fpsCamera;
        private readonly RectTransform _baseTransform;
        private readonly GameObject _baseObject;
        private readonly Canvas _canvas;
        private readonly Image _borderImage;
        private readonly Image _pulseImage;
        private readonly Image _backgroundImage;
        private readonly Vector3 _initialScale;

        private GameObject? _compassGlass;
        private bool _compassVisible;
        private readonly System.Lazy<(RectTransform Plate, Text Text)?> _extractionLabel;
        private string? _extractionName;
        private float _extractionY;

        // Build the Unity 6 hierarchy from the original PNGs and prefab dimensions. The bundled
        // Unity 2019 prefabs reference the old uGUI scripts.
        public static GameObject CreateRoot(GameObject camera)
        {
            var root = new GameObject("RadarHUD", Il2CppType.Of<RectTransform>());
            root.SetActive(false);
            root.transform.SetParent(camera.transform, false);
            root.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return root;
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 size)
        {
            var obj = new GameObject(name, Il2CppType.Of<RectTransform>());
            var rect = obj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
            return rect;
        }

        private Image CreateLayer(string name, Sprite sprite, float size = 0)
        {
            var rect = CreateRect(name, _baseTransform, size > 0 ? new Vector2(size, size) : sprite.rect.size);
            rect.localScale = Vector3.one * LayerScale;
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.sprite = sprite;
            return image;
        }

        public static Image CreateBlip()
        {
            var rect = CreateRect("RadarEnemyBlip", BorderTransform, new Vector2(16, 16));
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = Color.clear;
            return image;
        }

        private (RectTransform Plate, Text Text)? CreateExtractionLabel()
        {
            Font? font;
            try
            {
                font = Resources.GetBuiltinResource(Il2CppType.Of<Font>(), "LegacyRuntime.ttf")?.Cast<Font>();
            }
            catch (System.Exception e)
            {
                RadarPlugin.Logger.LogWarning($"Could not load the extraction label font: {e.Message}");
                return null;
            }
            if (font == null) return null;

            // Parent to the fixed face so the label stays level while the icons rotate.
            var plate = CreateRect("ExtractionLabel", _baseTransform, Vector2.zero);
            var background = plate.gameObject.AddComponent<Image>();
            background.raycastTarget = false;
            background.color = new Color(0.02f, 0.04f, 0.05f, 0.88f);
            var rect = CreateRect("ExtractionName", plate, new Vector2(340f, 38f));
            var text = rect.gameObject.AddComponent<Text>();
            text.raycastTarget = false;
            text.font = font;
            text.fontSize = 28;
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = 28;
            text.color = Color.white;
            return (plate, text);
        }

        public void SetExtractionName(string? name, float radius = 0f)
        {
            if (name == null && _extractionName == null) return;
            if (_extractionLabel.Value is not { } label) return;

            if (name != _extractionName)
            {
                _extractionName = name;
                label.Plate.gameObject.SetActive(name != null);
                if (name == null) return;

                label.Text.text = name;
                label.Plate.sizeDelta = new Vector2(Mathf.Min(340f, label.Text.preferredWidth) + 24f, 40f);
            }

            // Only move the label if a pinned Classic icon would overlap it.
            const float restingY = 218f;
            const float clearance = 58f;
            float iconY = radius * LayerScale;
            float y = Mathf.Abs(iconY - restingY) < clearance ? iconY + clearance : restingY;
            if (y == _extractionY) return;
            label.Plate.anchoredPosition = new Vector2(0, y);
            _extractionY = y;
        }

        public RadarHudLayout(Transform hudRoot, GameObject fpsCamera)
        {
            _hudRoot = hudRoot;
            _fpsCamera = fpsCamera;
            _canvas = hudRoot.GetComponent<Canvas>();
            _baseTransform = CreateRect("Radar", hudRoot, new Vector2(1532, 769));
            _baseTransform.anchorMin = _baseTransform.anchorMax = Vector2.zero;
            _baseObject = _baseTransform.gameObject;
            _initialScale = _baseTransform.localScale;
            _extractionLabel = new(CreateExtractionLabel);

            _backgroundImage = CreateLayer("RadarBackground", AssetFileManager.Background);
            _pulseImage = CreateLayer("RadarPulse", AssetFileManager.Pulse);
            for (int i = 0; i < _directions.Length; i++)
                _directions[i] = CreateLayer("Bearing", AssetFileManager.Directions[i], 32);
            for (int i = 0; i < _range.Length; i++)
                _range[i] = CreateLayer("Range", AssetFileManager.Digits[0], 26);

            // Keep the square face fixed. Only the contact layer follows the player's heading.
            _borderImage = CreateLayer("RadarBorder", AssetFileManager.Border);
            BorderTransform = _borderImage.rectTransform;
            _pointer = CreateLayer("Player", AssetFileManager.Pointer, 40);

            var level = UnityEngine.Object.FindFirstObjectByType(Il2CppType.Of<LevelSettings>())?.Cast<LevelSettings>();
            Vector3 north = level != null ? level.NorthVector : Vector3.forward;
            _northBearing = Mathf.Atan2(north.x, north.z);
        }

        public void Apply()
        {
            if (RadarConfig.CompassEnabled.Value)
                ApplyCompassMode();
            else
                ApplyNormalMode();
        }

        public void ApplyStyle(float phase)
        {
            bool amber = RadarConfig.Style.Value == RadarStyle.Amber;
            _borderImage.enabled = IsClassic;
            _pointer.enabled = !IsClassic;

            _backgroundImage.sprite = IsClassic ? AssetFileManager.Background :
                amber ? AssetFileManager.AmberFace : AssetFileManager.PhosphorFace;
            _pulseImage.sprite = IsClassic ? AssetFileManager.Pulse :
                amber ? AssetFileManager.AmberScan : AssetFileManager.PhosphorSweep;

            var size = Vector2.one * (IsClassic ? 600f : Diameter);
            _backgroundImage.rectTransform.sizeDelta = size;
            _pulseImage.rectTransform.sizeDelta = size;
            var tint = IsClassic ? RadarConfig.BackgroundColor.Value : Color.white;
            _backgroundImage.color = _pulseImage.color = _borderImage.color = tint;

            for (int i = 0; i < _directions.Length; i++)
            {
                _directions[i].enabled = !IsClassic && (!amber || i == 0);
                _directions[i].color = amber ? AmberText : new Color(0.54f, 1f, 0.76f);
            }

            UpdateRange();
            _pulseImage.rectTransform.localRotation = Quaternion.identity;
            _pulseImage.rectTransform.anchoredPosition = Vector2.zero;
            UpdateSweep(phase);
        }

        private static readonly Color AmberText = new Color(1f, 0.76f, 0.14f);

        public void UpdateRange()
        {
            int metres = RadarConfig.OuterRange.Value;
            bool amber = RadarConfig.Style.Value == RadarStyle.Amber;
            // Work right-to-left from the M suffix. The configured range spans 32 to 1024 m.
            for (int i = 0; i < _range.Length; i++)
            {
                Image glyph = _range[i];
                glyph.enabled = amber && metres > 0;
                if (!glyph.enabled) continue;

                glyph.color = AmberText;
                glyph.sprite = AssetFileManager.Digits[i == 0 ? 10 : metres % 10];
                glyph.rectTransform.anchoredPosition = new Vector2(169 - i * 14 - (i > 0 ? 6 : 0), -214) * LayerScale;
                if (i > 0) metres /= 10;
            }
        }

        /// <summary>
        /// Applies the configured screen position. No-op in compass mode, where the HUD is positioned
        /// by the compass glass instead.
        /// </summary>
        public void ApplyPosition()
        {
            if (RadarConfig.CompassEnabled.Value) return;

            _baseTransform.position = new Vector2(RadarConfig.OffsetX.Value, RadarConfig.OffsetY.Value);
        }

        /// <summary>Applies the configured HUD size. No-op in compass mode, which has a fixed scale.</summary>
        public void ApplyScale()
        {
            if (RadarConfig.CompassEnabled.Value) return;

            _baseTransform.localScale = _initialScale * RadarConfig.HudSize.Value;
        }

        public void SetPulseVisible(bool visible) => _pulseImage.enabled = visible;

        public void UpdateSweep(float phase)
        {
            RectTransform sweep = _pulseImage.rectTransform;
            if (RadarConfig.Style.Value == RadarStyle.Amber)
            {
                // Shorten the scan line as it passes through the chamfered corners.
                float y = Mathf.Lerp(230f, -230f, phase);
                float halfWidth = Mathf.Min(244f, 447f - Mathf.Abs(y));
                sweep.sizeDelta = new Vector2(2f * halfWidth, 32f);
                sweep.anchoredPosition = new Vector2(0, y * LayerScale);
            }
            else
            {
                sweep.localEulerAngles = new Vector3(0, 0, -360f * phase);
            }
        }

        public void UpdateHeading()
        {
            // Overlay contacts rotate with their parent. On compass glass the projection
            // itself accounts for the orientation and the compass's 30 degree offset.
            if (RadarConfig.CompassEnabled.Value)
            {
                Vector3 forward = BorderTransform.rotation * Vector3.forward;
                CompassOffset = Mathf.Atan2(forward.x, forward.z) + Mathf.PI / 6f;
                HeadingDegrees = 0;
            }
            else
            {
                HeadingDegrees = _hudRoot.parent.eulerAngles.y;
                BorderTransform.eulerAngles = new Vector3(0, 0, HeadingDegrees);
                CompassOffset = 0;
            }

            if (IsClassic) return;

            float north = _northBearing - HeadingDegrees * Mathf.Deg2Rad - CompassOffset;
            bool amber = RadarConfig.Style.Value == RadarStyle.Amber;
            float labelRadius = (amber ? 219f : 213f) * LayerScale;
            int count = amber ? 1 : 4;
            for (int i = 0; i < count; i++)
            {
                float angle = north + i * Mathf.PI * 0.5f;
                _directions[i].rectTransform.anchoredPosition =
                    new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * labelRadius;
            }
        }

        public void SetCompassParent(bool attachToCompass) =>
            _hudRoot.SetParent(attachToCompass && _compassGlass != null ? _compassGlass.transform : _fpsCamera.transform);

        /// <summary>
        /// Latches the radar onto the compass glass once it exists. The glass is spawned lazily by the
        /// game, so this has to keep looking until it turns up.
        /// </summary>
        public void TickCompass()
        {
            // Player.FirearmController.CurrentCompassState reports false even with the compass equipped,
            // so the radar is shown unconditionally while compass mode is on.
            if (!_compassVisible)
            {
                _compassVisible = true;
                _baseObject.SetActive(true);
                SetCompassParent(true);
            }

            if (_compassGlass != null) return;

            _compassGlass = GameObject.Find(CompassGlassName);
            if (_compassGlass == null || _hudRoot.parent == _compassGlass.transform) return;

            _hudRoot.SetParent(_compassGlass.transform, false);
            _hudRoot.localPosition = Vector3.zero;
            _hudRoot.localRotation = Quaternion.identity;
            _hudRoot.localScale = Vector3.one;
        }

        private void ApplyNormalMode()
        {
            RadarPlugin.Logger.LogDebug("Radar HUD: screen overlay mode");

            _compassGlass = null;
            if (_canvas != null)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.worldCamera = null;
            }

            _hudRoot.SetParent(_fpsCamera.transform, false);
            _hudRoot.rotation = Quaternion.identity;

            ApplyPosition();
            _baseTransform.rotation = Quaternion.identity;
            ApplyScale();
            BorderTransform.rotation = Quaternion.identity;
            _baseObject.SetActive(true);
        }

        private void ApplyCompassMode()
        {
            RadarPlugin.Logger.LogDebug("Radar HUD: compass mode");

            if (_canvas != null)
            {
                _canvas.renderMode = RenderMode.WorldSpace;
                _canvas.worldCamera = Camera.main;
            }

            SetCompassParent(true);
            _hudRoot.localPosition = Vector3.zero;
            _hudRoot.localRotation = Quaternion.identity;

            _baseTransform.localPosition = new Vector3(0, 0, 0.001f);
            _baseTransform.localRotation = Quaternion.Euler(0, -180, 0);
            _baseTransform.localScale = Vector3.one * CompassScale;
            BorderTransform.localRotation = Quaternion.identity;
        }
    }
}
