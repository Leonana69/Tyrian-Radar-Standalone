using SPTushonka.Reflection.Il2Cpp;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Radar
{
    /// <summary>
    /// Loads the radar sprites out of the assembly's embedded resources.
    /// </summary>
    /// <remarks>
    /// Every blip set is a triple: level, above the player, below the player.
    /// </remarks>
    internal static class AssetFileManager
    {
        private const string ResourcePrefix = "Radar.bundle.";
        public static Sprite Background { get; private set; } = null!;
        public static Sprite Border { get; private set; } = null!;
        public static Sprite Pulse { get; private set; } = null!;
        public static Sprite[] NormalEnemyBlips { get; private set; } = new Sprite[3];
        public static Sprite[] BossEnemyBlips { get; private set; } = new Sprite[3];
        public static Sprite[] DeadEnemyBlips { get; private set; } = new Sprite[3];
        public static Sprite[] LootBlips { get; private set; } = new Sprite[3];
        public static Sprite[] BtrBlips { get; private set; } = new Sprite[3];
        public static Sprite[] MineBlips { get; private set; } = new Sprite[3];
        public static Sprite[] ExfiltrationBlips { get; private set; } = new Sprite[3];

        internal static bool Loaded { get; private set; }

        internal static void Load()
        {
            if (Loaded) return;

            Background = LoadSprite("RadarBackground.png");
            Border = LoadSprite("RadarBorder.png");
            Pulse = LoadSprite("RadarPulse.png");
            NormalEnemyBlips = LoadBlipSet("normal_enemy");
            BossEnemyBlips = LoadBlipSet("boss_enemy");
            DeadEnemyBlips = LoadBlipSet("dead_enemy");
            LootBlips = LoadBlipSet("loot");
            BtrBlips = LoadBlipSet("btr");
            MineBlips = LoadBlipSet("mine");
            ExfiltrationBlips = LoadBlipSet("exfiltraction");

            Loaded = true;
            RadarPlugin.Logger.LogInfo("Radar assets loaded.");
        }

        private static Sprite[] LoadBlipSet(string name) => new[]
        {
            LoadSprite($"{name}.png"),
            LoadSprite($"{name}_up.png"),
            LoadSprite($"{name}_down.png"),
        };

        private static Sprite LoadSprite(string fileName)
        {
            string resourceName = ResourcePrefix + fileName;

            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            if (stream == null)
                throw new FileNotFoundException($"Missing embedded resource {resourceName}");

            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, buffer.ToArray(), true))
                throw new InvalidDataException($"Failed to decode {resourceName}");

            texture.KeepLoaded();
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;

            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f).KeepLoaded();
        }
    }
}
