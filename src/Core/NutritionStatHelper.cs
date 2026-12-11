using System;
using System.Collections.Generic;
using UnityEngine;
using VikingLib.Stats;
using VikingNutrition.Data;

namespace VikingNutrition.Core
{
    /// <summary>
    /// Centralized mathematical and display helper bridging VikingNutrition's stat definitions
    /// with VikingLib's 3-Tier CharacterStatManager invariants.
    /// </summary>
    public static class NutritionStatHelper
    {
        /// <summary>
        /// Strictly permitted 17-stat signature palette for food items.
        /// Explicitly excludes FoodDurationMultiplier, JumpHeight, DodgeEfficiency, SwimEfficiency,
        /// ResistanceFrost, ResistanceFire, StaggerResistance, BlockPowerMultiplier, and MaxCarryWeight.
        /// </summary>
        private static readonly HashSet<CharacterStatType> AllowedSignatureStats = new()
        {
            // Offense
            CharacterStatType.DamageMelee,
            CharacterStatType.DamageRanged,
            CharacterStatType.DamageMagic,
            CharacterStatType.AttackSpeed,
            CharacterStatType.DamageAgainstBosses,
            CharacterStatType.StaggerDamage,

            // Mobility
            CharacterStatType.RunSpeed,
            CharacterStatType.SwimSpeed,
            CharacterStatType.SprintEfficiency,

            // Defense
            CharacterStatType.ResistancePhysical,
            CharacterStatType.ResistanceElemental,
            CharacterStatType.ResistancePoison,
            CharacterStatType.BodyArmor,

            // Sustain & Utility
            CharacterStatType.HealthRegen,
            CharacterStatType.StaminaRegen,
            CharacterStatType.EitrRegen,
            CharacterStatType.ToolStaminaEfficiency
        };

        /// <summary>
        /// Returns true if <paramref name="stat"/> is permitted as a food signature stat.
        /// </summary>
        public static bool IsAllowedSignatureStat(CharacterStatType stat) => AllowedSignatureStats.Contains(stat);

        /// <summary>
        /// Returns true if <paramref name="stat"/> is a continuous Resistance stat
        /// (which ONLY permits Tier 3 Compounding Multipliers in VikingLib).
        /// </summary>
        public static bool IsResistanceStat(CharacterStatType stat) => stat switch
        {
            CharacterStatType.ResistancePhysical or
            CharacterStatType.ResistanceElemental or
            CharacterStatType.ResistanceSlashing or
            CharacterStatType.ResistanceBlunt or
            CharacterStatType.ResistancePiercing or
            CharacterStatType.ResistanceFire or
            CharacterStatType.ResistanceFrost or
            CharacterStatType.ResistanceLightning or
            CharacterStatType.ResistancePoison or
            CharacterStatType.ResistanceSpirit or
            CharacterStatType.ResistanceChop or
            CharacterStatType.ResistancePickaxe or
            CharacterStatType.ResistanceFall or
            CharacterStatType.ResistanceBleed => true,
            _ => false
        };

        /// <summary>
        /// Returns true if VikingNutrition emits Tier 1 Flat modifiers for this stat.
        /// </summary>
        public static bool IsFlatStat(CharacterStatType stat) => stat switch
        {
            CharacterStatType.MaxHealth or
            CharacterStatType.MaxStamina or
            CharacterStatType.MaxEitr or
            CharacterStatType.BodyArmor or
            CharacterStatType.HealthRegen => true,
            _ => false
        };

        /// <summary>
        /// Converts a positive magnitude into the mathematically correct VikingLib <see cref="StatModifier"/>:
        /// - Resistance* -> Tier 3 Multiplier (<c>1f - reduction</c>, clamped to [0.20, 1.0])
        /// - Flat physical pools / BodyArmor / HealthRegen -> Tier 1 Flat (using strongly-typed PhysicalStat tokens)
        /// - All percentage / speed / efficiency / food effectiveness stats -> Tier 2 IncreasedPercent
        /// </summary>
        public static StatModifier? CreateModifier(
            CharacterStatType stat,
            float magnitude,
            string source,
            object owner)
        {
            if (Mathf.Abs(magnitude) <= 0.0001f) return null;

            if (IsResistanceStat(stat))
            {
                float factor = Mathf.Clamp(1f - magnitude, 0.20f, 1.0f);
                if (Mathf.Abs(factor - 1f) <= 0.0001f) return null;
                return StatModifier.Multiplier(stat, factor, source, null, owner);
            }

            if (IsFlatStat(stat))
            {
                PhysicalStat? physicalToken = stat switch
                {
                    CharacterStatType.MaxHealth => CharacterStats.MaxHealth,
                    CharacterStatType.MaxStamina => CharacterStats.MaxStamina,
                    CharacterStatType.MaxEitr => CharacterStats.MaxEitr,
                    CharacterStatType.BodyArmor => CharacterStats.BodyArmor,
                    CharacterStatType.HealthRegen => CharacterStats.HealthRegen,
                    _ => null
                };

                if (physicalToken != null)
                {
                    return StatModifier.Flat(physicalToken, magnitude, source, null, owner);
                }
            }

            return StatModifier.Increased(stat, magnitude, source, null, owner);
        }

        /// <summary>
        /// Creates a Tier 3 Resistance multiplier directly from a pre-compounded damage-taken factor (e.g. 0.94f).
        /// </summary>
        public static StatModifier? CreateResistanceMultiplierModifier(
            CharacterStatType stat,
            float damageTakenMultiplier,
            string source,
            object owner)
        {
            if (!IsResistanceStat(stat)) return null;
            float clamped = Mathf.Clamp(damageTakenMultiplier, 0.20f, 1.0f);
            if (Mathf.Abs(clamped - 1f) <= 0.0001f) return null;
            return StatModifier.Multiplier(stat, clamped, source, null, owner);
        }

        /// <summary>
        /// Returns a clean, human-readable stat name for tooltips and UI panels.
        /// </summary>
        public static string GetDisplayName(CharacterStatType stat) => stat switch
        {
            CharacterStatType.MaxHealth => "Max Health",
            CharacterStatType.MaxStamina => "Max Stamina",
            CharacterStatType.MaxEitr => "Max Eitr",
            CharacterStatType.DamageMelee => "Melee Damage",
            CharacterStatType.DamageRanged => "Ranged Damage",
            CharacterStatType.DamageMagic => "Magic Damage",
            CharacterStatType.AttackSpeed => "Attack Speed",
            CharacterStatType.DamageAgainstBosses => "Boss Damage",
            CharacterStatType.StaggerDamage => "Stagger Power",
            CharacterStatType.RunSpeed => "Sprint Speed",
            CharacterStatType.SwimSpeed => "Swim Speed",
            CharacterStatType.SprintEfficiency => "Sprint Efficiency",
            CharacterStatType.ResistancePhysical => "Physical Resistance",
            CharacterStatType.ResistanceElemental => "Elemental Resistance",
            CharacterStatType.ResistancePoison => "Poison Resistance",
            CharacterStatType.BodyArmor => "Body Armor",
            CharacterStatType.HealthRegen => "Health Regen",
            CharacterStatType.StaminaRegen => "Stamina Regen",
            CharacterStatType.EitrRegen => "Eitr Regen",
            CharacterStatType.ToolStaminaEfficiency => "Tool Stamina Efficiency",
            CharacterStatType.FoodHealthEffectiveness => "Food Health Effectiveness",
            CharacterStatType.FoodStaminaEffectiveness => "Food Stamina Effectiveness",
            CharacterStatType.FoodEitrEffectiveness => "Food Eitr Effectiveness",
            CharacterStatType.FoodHealthRegenEffectiveness => "Food Regen Effectiveness",
            _ => stat.ToString()
        };

        /// <summary>
        /// Formats a stat magnitude with units and label (e.g. "+5% Melee Damage", "+2.5 Body Armor", "+0.20 HP/s Health Regen").
        /// </summary>
        public static string FormatStatBonus(CharacterStatType stat, float magnitude, bool includeLabel = true)
        {
            string valueStr = FormatStatValueOnly(stat, magnitude);
            return includeLabel ? $"{valueStr} {GetDisplayName(stat)}" : valueStr;
        }

        /// <summary>
        /// Formats only the signed value with units (e.g. "+5%", "+2.5", "+0.20 HP/s").
        /// </summary>
        public static string FormatStatValueOnly(CharacterStatType stat, float magnitude)
        {
            string sign = magnitude >= 0f ? "+" : "";

            if (stat == CharacterStatType.HealthRegen)
            {
                return $"{sign}{magnitude:0.00} HP/s";
            }

            if (IsFlatStat(stat))
            {
                float rounded = Mathf.Round(magnitude);
                return Mathf.Abs(magnitude - rounded) < 0.05f
                    ? $"{sign}{rounded:0}"
                    : $"{sign}{magnitude:0.0}";
            }

            // Percentage / Resistance reduction / Efficiency
            float pct = magnitude * 100f;
            float roundedPct = Mathf.Round(pct);
            return Mathf.Abs(pct - roundedPct) < 0.05f
                ? $"{sign}{roundedPct:0}%"
                : $"{sign}{pct:0.0}%";
        }

        /// <summary>
        /// Formats a biome tier enum into a player-facing name.
        /// </summary>
        public static string GetBiomeDisplayName(FoodBiomeTier biome) => biome switch
        {
            FoodBiomeTier.Meadows => "Meadows",
            FoodBiomeTier.BlackForest => "Black Forest",
            FoodBiomeTier.Ocean => "Ocean",
            FoodBiomeTier.Swamp => "Swamp",
            FoodBiomeTier.Mountain => "Mountain",
            FoodBiomeTier.Plains => "Plains",
            FoodBiomeTier.Mistlands => "Mistlands",
            FoodBiomeTier.Ashlands => "Ashlands",
            FoodBiomeTier.DeepNorth => "Deep North",
            _ => biome.ToString()
        };

        /// <summary>
        /// Formats a duration in seconds into a compact readable string (e.g. "3h 20m", "45m", "30s").
        /// </summary>
        public static string FormatDuration(float seconds)
        {
            if (seconds <= 0f) return "0s";
            int totalSec = Mathf.CeilToInt(seconds);
            int hours = totalSec / 3600;
            int mins = (totalSec % 3600) / 60;
            int secs = totalSec % 60;

            if (hours > 0)
            {
                return mins > 0 ? $"{hours}h {mins}m" : $"{hours}h";
            }
            if (mins > 0)
            {
                return mins >= 10 || secs == 0 ? $"{mins}m" : $"{mins}m {secs}s";
            }
            return $"{secs}s";
        }
    }
}
