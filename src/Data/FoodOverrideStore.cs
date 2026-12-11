using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using Newtonsoft.Json;
using UnityEngine;
using VikingLib.Stats;
using VikingNutrition.Core;

namespace VikingNutrition.Data
{
    /// <summary>
    /// Handles loading and template generation for user/modpack overrides at
    /// <c>BepInEx/config/VikingNutrition_Overrides.json</c> using <see cref="JsonConvert"/>.
    /// </summary>
    public static class FoodOverrideStore
    {
        public const string FileName = "VikingNutrition_Overrides.json";

        public static string FilePath => Path.Combine(Paths.ConfigPath, FileName);

        [Serializable]
        public sealed class OverrideFileSchema
        {
            public int SchemaVersion = 1;
            public string Notes =
                "Optional per-food overrides for VikingNutrition. Leave string fields empty or numeric fields at -1 to keep catalog/auto defaults. " +
                "Valid Biomes: Meadows, BlackForest, Ocean, Swamp, Mountain, Plains, Mistlands, Ashlands, DeepNorth. " +
                "Valid SignatureStats: None, DamageMelee, DamageRanged, DamageMagic, AttackSpeed, DamageAgainstBosses, StaggerDamage, " +
                "RunSpeed, SwimSpeed, SprintEfficiency, ResistancePhysical, ResistanceElemental, ResistancePoison, BodyArmor, " +
                "HealthRegen, StaminaRegen, EitrRegen, ToolStaminaEfficiency.";
            public List<FoodOverrideEntry> Overrides = new();
        }

        [Serializable]
        public sealed class FoodOverrideEntry
        {
            public string PrefabName = string.Empty;
            public string Biome = string.Empty;
            public string Categories = string.Empty;
            public float BaseMultiplierOverride = -1f;
            public string SignatureStat = string.Empty;
            public float SignatureValue = -1f;
            public float LongTermStrength = -1f;
            public float LongTermDurationMultiplier = -1f;
        }

        /// <summary>
        /// Loads all valid override entries from <see cref="FilePath"/>.
        /// Creates a clean empty template file on first launch so server admins can inspect the schema.
        /// </summary>
        public static List<FoodOverrideEntry> LoadOverrides()
        {
            var result = new List<FoodOverrideEntry>();

            try
            {
                if (!File.Exists(FilePath))
                {
                    WriteTemplateFile();
                    return result;
                }

                string json = File.ReadAllText(FilePath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return result;
                }

                var parsed = JsonConvert.DeserializeObject<OverrideFileSchema>(json);
                if (parsed?.Overrides == null)
                {
                    return result;
                }

                foreach (var entry in parsed.Overrides)
                {
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.PrefabName))
                    {
                        result.Add(entry);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[VikingNutrition] Failed to read {FileName}: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// Applies a single JSON override entry onto an existing <see cref="FoodProfile"/>.
        /// Enforces the allowed signature stat palette (rejecting disallowed stats like FoodDurationMultiplier).
        /// </summary>
        public static FoodProfile ApplyOverride(FoodProfile baseProfile, FoodOverrideEntry entry)
        {
            FoodBiomeTier? biome = null;
            if (!string.IsNullOrWhiteSpace(entry.Biome))
            {
                if (Enum.TryParse(entry.Biome.Trim(), ignoreCase: true, out FoodBiomeTier parsedBiome))
                {
                    biome = parsedBiome;
                }
                else
                {
                    Plugin.Log.LogWarning($"[VikingNutrition] Override for '{entry.PrefabName}' has unknown Biome '{entry.Biome}'.");
                }
            }

            FoodCategoryFlags? categories = null;
            if (!string.IsNullOrWhiteSpace(entry.Categories))
            {
                if (Enum.TryParse(entry.Categories.Trim(), ignoreCase: true, out FoodCategoryFlags parsedCats))
                {
                    categories = parsedCats;
                }
                else
                {
                    Plugin.Log.LogWarning($"[VikingNutrition] Override for '{entry.PrefabName}' has unknown Categories '{entry.Categories}'.");
                }
            }

            float? baseMultOverride = entry.BaseMultiplierOverride >= 0f
                ? Mathf.Clamp(entry.BaseMultiplierOverride, 0.10f, 3.0f)
                : null;

            CharacterStatType? sigStat = null;
            bool clearSigStat = false;
            if (!string.IsNullOrWhiteSpace(entry.SignatureStat))
            {
                string trimmed = entry.SignatureStat.Trim();
                if (trimmed.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    clearSigStat = true;
                }
                else if (Enum.TryParse(trimmed, ignoreCase: true, out CharacterStatType parsedStat))
                {
                    if (NutritionStatHelper.IsAllowedSignatureStat(parsedStat))
                    {
                        sigStat = parsedStat;
                    }
                    else
                    {
                        Plugin.Log.LogWarning(
                            $"[VikingNutrition] Override for '{entry.PrefabName}' requested disallowed SignatureStat '{parsedStat}'. Ignored.");
                    }
                }
                else
                {
                    Plugin.Log.LogWarning($"[VikingNutrition] Override for '{entry.PrefabName}' has unknown SignatureStat '{entry.SignatureStat}'.");
                }
            }

            float? sigVal = entry.SignatureValue >= 0f ? entry.SignatureValue : null;
            float? ltStrength = entry.LongTermStrength >= 0f ? Mathf.Clamp(entry.LongTermStrength, 0f, 1.0f) : null;
            float? ltDurMult = entry.LongTermDurationMultiplier > 0f ? Mathf.Clamp(entry.LongTermDurationMultiplier, 0.1f, 10.0f) : null;

            return baseProfile.WithOverride(
                biome: biome,
                categories: categories,
                baseMultiplierOverride: baseMultOverride,
                signatureStat: sigStat,
                clearSignatureStat: clearSigStat,
                signatureValue: sigVal,
                longTermStrength: ltStrength,
                longTermDurationMultiplier: ltDurMult);
        }

        private static void WriteTemplateFile()
        {
            try
            {
                Directory.CreateDirectory(Paths.ConfigPath);
                var template = new OverrideFileSchema();
                string json = JsonConvert.SerializeObject(template, Formatting.Indented);
                File.WriteAllText(FilePath, json);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[VikingNutrition] Could not write template {FileName}: {ex.Message}");
            }
        }
    }
}
