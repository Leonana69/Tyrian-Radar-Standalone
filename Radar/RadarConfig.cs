using BepInEx.Unity.IL2CPP.Configuration;
using BepInEx.Configuration;
using UnityEngine;

namespace Radar
{
    internal static class RadarStyle
    {
        public const string Phosphor = "Phosphor Green";
        public const string Amber = "Amber Tactical";
        public const string Classic = "Classic";
    }

    /// <summary>
    /// Every BepInEx setting the radar exposes, grouped by the section it appears under in the F12 menu.
    /// </summary>
    /// <remarks>
    /// Section names and key strings are the on-disk config format. Changing one silently resets that
    /// setting for every existing user, so they are kept verbatim - only the C# identifiers are ours.
    /// Keys are looked up through <see cref="Locales"/>, which means <see cref="Language"/> has to be
    /// bound before anything else.
    /// </remarks>
    internal static class RadarConfig
    {
        private const string BaseSection = "Base Settings";
        private const string AdvancedSection = "Advanced Settings";
        private const string ColorSection = "Color Settings";
        private const string UiSection = "UI Settings";

        // Base
        public static ConfigEntry<string> Language { get; private set; } = null!;
        public static ConfigEntry<bool> Enabled { get; private set; } = null!;
        public static ConfigEntry<KeyboardShortcut> ToggleRadarKey { get; private set; } = null!;
        public static ConfigEntry<bool> PulseEnabled { get; private set; } = null!;
        public static ConfigEntry<bool> FireModeEnabled { get; private set; } = null!;
        public static ConfigEntry<bool> CompassEnabled { get; private set; } = null!;
        public static ConfigEntry<bool> MinefieldEnabled { get; private set; } = null!;
        public static ConfigEntry<bool> ExfilEnabled { get; private set; } = null!;

        // Advanced
        public static ConfigEntry<bool> CorpseEnabled { get; private set; } = null!;
        public static ConfigEntry<bool> CorpseTypeEnabled { get; private set; } = null!;
        public static ConfigEntry<KeyboardShortcut> ToggleCorpseKey { get; private set; } = null!;
        public static ConfigEntry<bool> LootEnabled { get; private set; } = null!;
        public static ConfigEntry<bool> WishlistLootEnabled { get; private set; } = null!;
        public static ConfigEntry<KeyboardShortcut> ToggleLootKey { get; private set; } = null!;
        public static ConfigEntry<bool> LootValuePerSlot { get; private set; } = null!;

        // UI
        public static ConfigEntry<string> Style { get; private set; } = null!;
        public static ConfigEntry<float> HudSize { get; private set; } = null!;
        public static ConfigEntry<float> BlipSize { get; private set; } = null!;
        public static ConfigEntry<float> DistanceScale { get; private set; } = null!;
        public static ConfigEntry<float> HeightThreshold { get; private set; } = null!;
        public static ConfigEntry<int> OffsetX { get; private set; } = null!;
        public static ConfigEntry<int> OffsetY { get; private set; } = null!;
        public static ConfigEntry<int> OuterRange { get; private set; } = null!;
        public static ConfigEntry<int> InnerRange { get; private set; } = null!;
        public static ConfigEntry<float> ScanInterval { get; private set; } = null!;
        public static ConfigEntry<int> LootThreshold { get; private set; } = null!;

        // Colors
        public static ConfigEntry<Color> BossColor { get; private set; } = null!;
        public static ConfigEntry<Color> ScavColor { get; private set; } = null!;
        public static ConfigEntry<Color> UsecColor { get; private set; } = null!;
        public static ConfigEntry<Color> BearColor { get; private set; } = null!;
        public static ConfigEntry<Color> LootColor { get; private set; } = null!;
        public static ConfigEntry<Color> WishlistLootColor { get; private set; } = null!;
        public static ConfigEntry<Color> CorpseColor { get; private set; } = null!;
        public static ConfigEntry<Color> BackgroundColor { get; private set; } = null!;
        public static ConfigEntry<Color> MinefieldColor { get; private set; } = null!;

        // Configuration Manager reads these public fields by name from ConfigDescription.Tags.
        // These affect only F12. The section and key passed to BepInEx still identify the saved value.
        private sealed class ConfigurationManagerAttributes
        {
            public string Category = "";
            public string DispName = "";
            public int Order;
            public bool? IsAdvanced;
        }

        public static void Bind(ConfigFile config)
        {
            // The language has to be bound first, even though it appears last in the Radar group.
            var languageMenu = new ConfigurationManagerAttributes { DispName = "Language", Order = int.MinValue };
            Language = config.Bind(BaseSection, "Language", "EN",
                new ConfigDescription("Restart the game to apply the menu language.",
                    new AcceptableValueList<string>("EN", "ZH", "RU", "KO"), languageMenu));

            var group = Key("menu_radar");
            languageMenu.Category = group;
            int order = 0;

            // F12 groups by first appearance, then sorts by descending Order within each group.
            ConfigEntry<T> Option<T>(string section, string id, T value,
                AcceptableValueBase? limits = null, bool advanced = false)
            {
                string key = Key(id);
                var menu = new ConfigurationManagerAttributes
                {
                    Category = group,
                    DispName = Locales.GetTranslatedString(id + "_label", key),
                    Order = --order,
                    IsAdvanced = advanced
                };
                string help = Locales.GetTranslatedString(id + "_info", "");
                return config.Bind(section, key, value, new ConfigDescription(help, limits, menu));
            }

            Enabled = Option(BaseSection, "radar_enable", true);
            Style = Option(UiSection, "radar_style", RadarStyle.Phosphor,
                new AcceptableValueList<string>(RadarStyle.Phosphor, RadarStyle.Amber, RadarStyle.Classic));
            PulseEnabled = Option(BaseSection, "radar_pulse_enable", true);
            CompassEnabled = Option(BaseSection, "radar_compass_enable", false, advanced: true);

            group = Key("menu_layout");
            HudSize = Option(UiSection, "radar_hud_size", 0.8f, new AcceptableValueRange<float>(0f, 1f));
            BlipSize = Option(UiSection, "radar_blip_size", 0.7f, new AcceptableValueRange<float>(0f, 1f));
            OffsetX = Option(UiSection, "radar_x_position", 300, new AcceptableValueRange<int>(0, 4000));
            OffsetY = Option(UiSection, "radar_y_position", 150, new AcceptableValueRange<int>(0, 3000));

            group = Key("menu_scan");
            OuterRange = Option(UiSection, "radar_outer_range", 128, new AcceptableValueRange<int>(32, 1024));
            ScanInterval = Option(UiSection, "radar_scan_interval", 1f, new AcceptableValueRange<float>(0.1f, 30f));
            InnerRange = Option(UiSection, "radar_inner_range", 0, new AcceptableValueRange<int>(0, 64), advanced: true);
            DistanceScale = Option(UiSection, "radar_distance_scale", 0.7f, new AcceptableValueRange<float>(0.1f, 2f), advanced: true);
            HeightThreshold = Option(UiSection, "radar_y_height_threshold", 1f, new AcceptableValueRange<float>(1f, 4f), advanced: true);

            group = Key("menu_markers");
            FireModeEnabled = Option(BaseSection, "radar_fire_mode_enable", false);
            CorpseEnabled = Option(AdvancedSection, "radar_corpse_enable", false);
            CorpseTypeEnabled = Option(AdvancedSection, "radar_corpse_type_enable", false, advanced: true);
            ExfilEnabled = Option(BaseSection, "radar_exfil_enable", false);
            MinefieldEnabled = Option(BaseSection, "radar_minefield_enable", false);

            group = Key("menu_loot");
            LootEnabled = Option(AdvancedSection, "radar_loot_enable", false);
            LootThreshold = Option(UiSection, "radar_loot_threshold", 30000, new AcceptableValueRange<int>(5000, 200000));
            LootValuePerSlot = Option(AdvancedSection, "radar_loot_per_slot", false);
            WishlistLootEnabled = Option(AdvancedSection, "radar_wishlist_enable", false);

            group = Key("menu_keys");
            ToggleRadarKey = Option(BaseSection, "radar_enable_shortcut", new KeyboardShortcut(KeyCode.F10));
            ToggleLootKey = Option(AdvancedSection, "radar_loot_shortcut", new KeyboardShortcut(KeyCode.F9));
            ToggleCorpseKey = Option(AdvancedSection, "radar_corpse_shortcut", new KeyboardShortcut(KeyCode.F11));

            group = Key("menu_dot_colors");
            UsecColor = Option(ColorSection, "radar_usec_blip_color", new Color(1f, 1f, 0f));
            BearColor = Option(ColorSection, "radar_bear_blip_color", new Color(1f, 0.5f, 0f));
            ScavColor = Option(ColorSection, "radar_scav_blip_color", new Color(0f, 1f, 0f));
            BossColor = Option(ColorSection, "radar_boss_blip_color", new Color(1f, 0f, 0f));
            CorpseColor = Option(ColorSection, "radar_corpse_blip_color", new Color(0.5f, 0.5f, 0.5f));
            LootColor = Option(ColorSection, "radar_loot_blip_color", new Color(0.9f, 0.5f, 0.5f));
            WishlistLootColor = Option(ColorSection, "radar_wishlist_loot_blip_color", new Color(0.9f, 0.8f, 0.5f));

            group = Key("menu_other_colors");
            MinefieldColor = Option(ColorSection, "radar_minefield_color", new Color(0.7f, 0.7f, 0.7f, 0.3f), advanced: true);
            BackgroundColor = Option(ColorSection, "radar_background_color", new Color(0f, 0.7f, 0.85f), advanced: true);
        }

        private static string Key(string id) => Locales.GetTranslatedString(id);
    }
}
