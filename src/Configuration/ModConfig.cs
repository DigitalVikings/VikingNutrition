using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using VikingLib.Configuration;
using VikingNutrition.Data;

namespace VikingNutrition.Configuration
{
    /// <summary>
    /// Server-authoritative BepInEx configuration for VikingNutrition.
    /// Follows sequential two-digit section numbering and deterministic ConfigurationManager ordering.
    /// </summary>
    public static class ModConfig
    {
        private const string SectionGeneral = "01 - General";
        private const string SectionBiomeScaling = "02 - Biome Scaling";
        private const string SectionActiveMeals = "03 - Active Meals";
        private const string SectionLongHorizon = "04 - Long Horizon";
        private const string SectionAchievements = "05 - Achievements";

        // --- 01 - General ---
        public static ConfigEntry<bool> Enabled { get; private set; } = null!;
        public static ConfigEntry<KeyCode> HubHotkey { get; private set; } = null!;
        public static ConfigEntry<bool> ShowUnlockToasts { get; private set; } = null!;
        public static ConfigEntry<bool> EnableDebugLogging { get; private set; } = null!;

        // --- 02 - Biome Scaling ---
        public static ConfigEntry<bool> EnableBiomeTrim { get; private set; } = null!;
        public static ConfigEntry<float> JerkyBaseMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> MeadowsMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> BlackForestMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> OceanMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> SwampMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> MountainMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> PlainsMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> MistlandsMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> AshlandsMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> DeepNorthMultiplier { get; private set; } = null!;

        // --- 03 - Active Meals ---
        public static ConfigEntry<bool> EnableSignatureStats { get; private set; } = null!;
        public static ConfigEntry<float> SignatureStatScale { get; private set; } = null!;

        // --- 04 - Long Horizon ---
        public static ConfigEntry<bool> EnableLongHorizonEchoes { get; private set; } = null!;
        public static ConfigEntry<bool> ClearNourishmentOnDeath { get; private set; } = null!;
        public static ConfigEntry<float> DefaultEchoStrength { get; private set; } = null!;
        public static ConfigEntry<float> DefaultEchoDurationMultiplier { get; private set; } = null!;
        public static ConfigEntry<float> EchoFalloffExponent { get; private set; } = null!;
        public static ConfigEntry<float> DigestionGatePercent { get; private set; } = null!;
        public static ConfigEntry<float> DeathDurationLossPercent { get; private set; } = null!;

        // --- 05 - Achievements ---
        public static ConfigEntry<bool> EnableAchievements { get; private set; } = null!;
        public static ConfigEntry<float> AchievementRewardScale { get; private set; } = null!;
        public static ConfigEntry<float> AchievementRequirementScale { get; private set; } = null!;

        /// <summary>
        /// Fired whenever any balance or behavior configuration entry changes at runtime.
        /// </summary>
        public static event Action? OnConfigChanged;

        public static void Init(ConfigFile config)
        {
            // [01 - General]
            Enabled = Bind(
                config,
                SectionGeneral,
                "Enabled",
                true,
                "Master switch to enable or disable all VikingNutrition systems.",
                order: 100,
                isAdminOnly: true);

            HubHotkey = Bind(
                config,
                SectionGeneral,
                "HubHotkey",
                KeyCode.None,
                "Optional client-side hotkey to jump directly to the Nutrition tab inside VikingHub (None disables direct hotkey).",
                order: 80,
                isAdminOnly: false);

            ShowUnlockToasts = Bind(
                config,
                SectionGeneral,
                "ShowUnlockToasts",
                true,
                "If true, displays top-left Valheim HUD notifications when Spice of Life achievements unlock.",
                order: 70,
                isAdminOnly: false);

            EnableDebugLogging = Bind(
                config,
                SectionGeneral,
                "EnableDebugLogging",
                false,
                "If true, logs detailed meal lock-in, echo tick, and auto-classification diagnostics to the BepInEx console.",
                order: 60,
                isAdminOnly: false);

            // [02 - Biome Scaling]
            EnableBiomeTrim = Bind(
                config,
                SectionBiomeScaling,
                "EnableBiomeTrim",
                true,
                "If true, non-destructively compresses raw vanilla food HP, Stamina, and Eitr pools by biome tier to re-budget power into signature stats, echoes, and achievements.",
                order: 100,
                isAdminOnly: true);

            JerkyBaseMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "JerkyBaseMultiplier",
                0.95f,
                "Base stat multiplier (x) applied to Jerky ration foods (Boar Jerky, Wolf Jerky, etc.). Default 0.95x keeps jerky punchy short-term.",
                order: 90,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            MeadowsMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "MeadowsMultiplier",
                0.85f,
                "Base stat multiplier (x) for Meadows tier foods. Default 0.85x (-15% trim).",
                order: 80,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            BlackForestMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "BlackForestMultiplier",
                0.82f,
                "Base stat multiplier (x) for Black Forest tier foods. Default 0.82x (-18% trim).",
                order: 75,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            OceanMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "OceanMultiplier",
                0.82f,
                "Base stat multiplier (x) for Ocean tier foods (Serpent Meat, Serpent Stew, Ocean Feast). Default 0.82x (-18% trim).",
                order: 70,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            SwampMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "SwampMultiplier",
                0.79f,
                "Base stat multiplier (x) for Swamp tier foods. Default 0.79x (-21% trim).",
                order: 65,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            MountainMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "MountainMultiplier",
                0.75f,
                "Base stat multiplier (x) for Mountain tier foods. Default 0.75x (-25% trim).",
                order: 60,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            PlainsMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "PlainsMultiplier",
                0.71f,
                "Base stat multiplier (x) for Plains tier foods. Default 0.71x (-29% trim).",
                order: 55,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            MistlandsMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "MistlandsMultiplier",
                0.67f,
                "Base stat multiplier (x) for Mistlands tier foods. Default 0.67x (-33% trim).",
                order: 50,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            AshlandsMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "AshlandsMultiplier",
                0.63f,
                "Base stat multiplier (x) for Ashlands tier foods. Default 0.63x (-37% trim).",
                order: 45,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            DeepNorthMultiplier = Bind(
                config,
                SectionBiomeScaling,
                "DeepNorthMultiplier",
                0.60f,
                "Base stat multiplier (x) for Deep North tier foods. Default 0.60x (-40% trim).",
                order: 40,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 1.50f),
                isAdminOnly: true);

            // [03 - Active Meals]
            EnableSignatureStats = Bind(
                config,
                SectionActiveMeals,
                "EnableSignatureStats",
                true,
                "If true, prepared foods grant their 1 curated signature stat while active (fading uniformly alongside the meal).",
                order: 100,
                isAdminOnly: true);

            SignatureStatScale = Bind(
                config,
                SectionActiveMeals,
                "SignatureStatScale",
                1.0f,
                "Global scale multiplier (x) applied to all food signature stat magnitudes (both active meals and echoes). Default 1.0x (100%).",
                order: 80,
                acceptableValues: new AcceptableValueRange<float>(0.0f, 3.0f),
                isAdminOnly: true);

            // [04 - Long Horizon]
            EnableLongHorizonEchoes = Bind(
                config,
                SectionLongHorizon,
                "EnableLongHorizonEchoes",
                true,
                "If true, meals that cross the digestion gate lock in a slowly decaying Long-Horizon Echo granting a fraction of their stats over an extended duration.",
                order: 100,
                isAdminOnly: true);

            ClearNourishmentOnDeath = Bind(
                config,
                SectionLongHorizon,
                "ClearNourishmentOnDeath",
                false,
                "If true, clears all active Long-Horizon Nourishment bonuses upon player death (active meal slots always clear with Valheim's food reset; culinary achievements and digested counts are never cleared). Default false preserves Nourishments across death.",
                order: 90,
                isAdminOnly: true);

            DefaultEchoStrength = Bind(
                config,
                SectionLongHorizon,
                "DefaultEchoStrength",
                0.10f,
                "Baseline strength fraction of a meal's effective stats carried into its Long-Horizon Echo (0.10 = 10%). Scales non-zero per-item echo strengths proportionally.",
                order: 80,
                acceptableValues: new AcceptableValueRange<float>(0.0f, 0.50f),
                isAdminOnly: true);

            DefaultEchoDurationMultiplier = Bind(
                config,
                SectionLongHorizon,
                "DefaultEchoDurationMultiplier",
                8.0f,
                "Baseline duration multiplier (x) of a food's normal burn time for Long-Horizon Echoes (8.0x turns a 25m meal into a 3h 20m echo).",
                order: 70,
                acceptableValues: new AcceptableValueRange<float>(1.0f, 24.0f),
                isAdminOnly: true);

            EchoFalloffExponent = Bind(
                config,
                SectionLongHorizon,
                "EchoFalloffExponent",
                0.30f,
                "Decay falloff exponent for Long-Horizon Echoes: factor = (remaining / max)^p. Default 0.30 matches vanilla Valheim food decay; set 0.0 for flat non-decaying echoes.",
                order: 60,
                acceptableValues: new AcceptableValueRange<float>(0.0f, 2.0f),
                isAdminOnly: true);

            DigestionGatePercent = Bind(
                config,
                SectionLongHorizon,
                "DigestionGatePercent",
                0.50f,
                "Remaining meal time fraction (0.50 = 50% remaining, matching Valheim's CanEatAgain threshold) at which a meal completes digestion and locks in its echo and achievement credit.",
                order: 50,
                acceptableValues: new AcceptableValueRange<float>(0.10f, 0.90f),
                isAdminOnly: true);

            DeathDurationLossPercent = Bind(
                config,
                SectionLongHorizon,
                "DeathDurationLossPercent",
                0.0f,
                "Fraction of remaining Long-Horizon Echo duration lost upon player death when ClearNourishmentOnDeath is false (0.0 = 0% loss, full persistence; 0.25 = lose 25% remaining duration).",
                order: 40,
                acceptableValues: new AcceptableValueRange<float>(0.0f, 1.0f),
                isAdminOnly: true);

            // [05 - Achievements]
            EnableAchievements = Bind(
                config,
                SectionAchievements,
                "EnableAchievements",
                true,
                "If true, enables Spice of Life culinary achievements and their permanent character stat rewards.",
                order: 100,
                isAdminOnly: true);

            AchievementRewardScale = Bind(
                config,
                SectionAchievements,
                "AchievementRewardScale",
                1.0f,
                "Global scale multiplier (x) applied to permanent stat rewards granted by unlocked achievements. Default 1.0x (100%).",
                order: 80,
                acceptableValues: new AcceptableValueRange<float>(0.0f, 3.0f),
                isAdminOnly: true);

            AchievementRequirementScale = Bind(
                config,
                SectionAchievements,
                "AchievementRequirementScale",
                1.0f,
                "Global scale multiplier (x) applied to serving count requirements for achievements. Default 1.0x (100%).",
                order: 70,
                acceptableValues: new AcceptableValueRange<float>(0.25f, 3.0f),
                isAdminOnly: true);

            config.SettingChanged += (_, _) => OnConfigChanged?.Invoke();
        }

        /// <summary>
        /// Returns the configured biome base stat multiplier for the given biome tier.
        /// </summary>
        public static float GetBiomeMultiplier(FoodBiomeTier biome) => biome switch
        {
            FoodBiomeTier.Meadows => MeadowsMultiplier.Value,
            FoodBiomeTier.BlackForest => BlackForestMultiplier.Value,
            FoodBiomeTier.Ocean => OceanMultiplier.Value,
            FoodBiomeTier.Swamp => SwampMultiplier.Value,
            FoodBiomeTier.Mountain => MountainMultiplier.Value,
            FoodBiomeTier.Plains => PlainsMultiplier.Value,
            FoodBiomeTier.Mistlands => MistlandsMultiplier.Value,
            FoodBiomeTier.Ashlands => AshlandsMultiplier.Value,
            FoodBiomeTier.DeepNorth => DeepNorthMultiplier.Value,
            _ => MeadowsMultiplier.Value
        };

        private static ConfigEntry<T> Bind<T>(
            ConfigFile config,
            string section,
            string key,
            T defaultValue,
            string description,
            int order,
            AcceptableValueBase? acceptableValues = null,
            bool isAdminOnly = false)
        {
            return ConfigHelper.Bind(
                config,
                section,
                key,
                defaultValue,
                description,
                order: order,
                acceptableValues: acceptableValues,
                isAdminOnly: isAdminOnly);
        }
    }
}
