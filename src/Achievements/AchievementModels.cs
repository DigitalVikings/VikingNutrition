using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using VikingLib.Stats;
using VikingNutrition.Configuration;
using VikingNutrition.Core;
using VikingNutrition.Data;

namespace VikingNutrition.Achievements
{
    /// <summary>
    /// High-level browsing categories for Spice of Life culinary achievements.
    /// </summary>
    public enum AchievementCategory
    {
        Biomes = 0,
        CulinarySets = 1,
        Milestones = 2,
        Iconic = 3
    }

    /// <summary>
    /// Evaluation rule governing how a culinary achievement's progress is measured from
    /// properly digested meals (meals crossing the 50% digestion gate).
    /// </summary>
    public enum AchievementRuleKind
    {
        /// <summary>Requires both unique prepared dishes and minimum prepared servings within a specific biome.</summary>
        BiomeTable = 0,

        /// <summary>Requires minimum prepared servings matching a cross-biome <see cref="FoodCategoryFlags"/> bit.</summary>
        CategoryServings = 1,

        /// <summary>Requires minimum unique digested dishes across all foods (curated and modded).</summary>
        LifetimeUnique = 2,

        /// <summary>Requires minimum total prepared (non-raw) servings digested across all biomes.</summary>
        LifetimeCookedServings = 3,

        /// <summary>Requires minimum digested servings of one iconic prefab (e.g. SerpentStew).</summary>
        SpecificPrefabServings = 4,

        /// <summary>Requires both unique dishes and minimum servings matching a <see cref="FoodCategoryFlags"/> bit.</summary>
        CategoryUniqueAndServings = 5,

        /// <summary>Requires minimum prepared servings in each of Valheim's 8 main terrestrial biomes.</summary>
        EveryMainRealmServings = 6
    }

    /// <summary>
    /// A single permanent stat reward granted upon unlocking an achievement.
    /// </summary>
    public readonly struct AchievementReward
    {
        public CharacterStatType Stat { get; }

        /// <summary>
        /// Unscaled reward magnitude (physical units for MaxHealth/MaxStamina/MaxEitr/BodyArmor/HealthRegen;
        /// decimal fraction for percentage/resistance/efficiency stats, e.g. 0.03 = +3%).
        /// </summary>
        public float Magnitude { get; }

        public AchievementReward(CharacterStatType stat, float magnitude)
        {
            Stat = stat;
            Magnitude = magnitude;
        }

        public float GetScaledMagnitude(float rewardScale)
        {
            return Magnitude * Mathf.Max(0f, rewardScale);
        }

        public string Format(float rewardScale = 1f)
        {
            return NutritionStatHelper.FormatStatBonus(Stat, GetScaledMagnitude(rewardScale));
        }
    }

    /// <summary>
    /// Immutable definition of a curated Spice of Life achievement.
    /// </summary>
    public sealed class AchievementDefinition
    {
        public string Id { get; }
        public string Title { get; }
        public AchievementCategory Category { get; }
        public AchievementRuleKind RuleKind { get; }
        public string DescriptionTemplate { get; }
        public FoodBiomeTier TargetBiome { get; }
        public FoodCategoryFlags TargetCategory { get; }
        public string? TargetPrefab { get; }
        public int BaseRequiredServings { get; }
        public int RequiredUnique { get; }
        public bool ExcludeTrivialRaw { get; }
        public IReadOnlyList<AchievementReward> Rewards { get; }

        public AchievementDefinition(
            string id,
            string title,
            AchievementCategory category,
            AchievementRuleKind ruleKind,
            string descriptionTemplate,
            int baseRequiredServings,
            int requiredUnique,
            AchievementReward[] rewards,
            FoodBiomeTier targetBiome = FoodBiomeTier.Meadows,
            FoodCategoryFlags targetCategory = FoodCategoryFlags.None,
            string? targetPrefab = null,
            bool excludeTrivialRaw = true)
        {
            Id = id;
            Title = title;
            Category = category;
            RuleKind = ruleKind;
            DescriptionTemplate = descriptionTemplate;
            BaseRequiredServings = baseRequiredServings;
            RequiredUnique = requiredUnique;
            Rewards = rewards;
            TargetBiome = targetBiome;
            TargetCategory = targetCategory;
            TargetPrefab = targetPrefab;
            ExcludeTrivialRaw = excludeTrivialRaw;
        }

        /// <summary>
        /// Returns the serving requirement scaled by <see cref="ModConfig.AchievementRequirementScale"/> (clamped &gt;= 1).
        /// Unique dish thresholds remain unscaled so every achievement stays 100% completable in vanilla Valheim.
        /// </summary>
        public int GetScaledServings()
        {
            if (BaseRequiredServings <= 0) return 0;
            float scale = ModConfig.AchievementRequirementScale != null
                ? ModConfig.AchievementRequirementScale.Value
                : 1.0f;
            return Mathf.Max(1, Mathf.RoundToInt(BaseRequiredServings * Mathf.Max(0.1f, scale)));
        }

        /// <summary>
        /// Formats the player-facing requirement sentence with current scaled serving targets.
        /// </summary>
        public string FormatDescription()
        {
            int servings = GetScaledServings();
            return DescriptionTemplate
                .Replace("{servings}", servings.ToString())
                .Replace("{unique}", RequiredUnique.ToString());
        }

        /// <summary>
        /// Formats all permanent stat rewards joined by bullets (e.g. "+4 Max Health • +3 Max Stamina • +4% Poison Resistance").
        /// </summary>
        public string FormatRewardsSummary(float rewardScale)
        {
            if (Rewards.Count == 0) return "None";
            if (Rewards.Count == 1) return Rewards[0].Format(rewardScale);

            var sb = new StringBuilder(96);
            for (int i = 0; i < Rewards.Count; i++)
            {
                if (i > 0) sb.Append("  •  ");
                sb.Append(Rewards[i].Format(rewardScale));
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Evaluated live progress snapshot for one achievement on a specific player.
    /// </summary>
    public sealed class AchievementProgress
    {
        public AchievementDefinition Definition { get; }
        public bool IsUnlocked { get; }

        public int PrimaryCurrent { get; }
        public int PrimaryTarget { get; }
        public string PrimaryUnit { get; }

        public bool HasSecondaryRequirement => SecondaryTarget > 0;
        public int SecondaryCurrent { get; }
        public int SecondaryTarget { get; }
        public string SecondaryUnit { get; }

        public float PrimaryRatio => PrimaryTarget > 0
            ? Mathf.Clamp01((float)PrimaryCurrent / PrimaryTarget)
            : 1f;

        public float SecondaryRatio => SecondaryTarget > 0
            ? Mathf.Clamp01((float)SecondaryCurrent / SecondaryTarget)
            : 1f;

        public float OverallProgress
        {
            get
            {
                if (IsUnlocked) return 1f;
                return HasSecondaryRequirement
                    ? (PrimaryRatio + SecondaryRatio) * 0.5f
                    : PrimaryRatio;
            }
        }

        public string ProgressSummary { get; }
        public string HintText { get; }

        public AchievementProgress(
            AchievementDefinition definition,
            bool isUnlocked,
            int primaryCurrent,
            int primaryTarget,
            string primaryUnit,
            int secondaryCurrent,
            int secondaryTarget,
            string secondaryUnit,
            string progressSummary,
            string hintText)
        {
            Definition = definition;
            IsUnlocked = isUnlocked;
            PrimaryCurrent = primaryCurrent;
            PrimaryTarget = primaryTarget;
            PrimaryUnit = primaryUnit;
            SecondaryCurrent = secondaryCurrent;
            SecondaryTarget = secondaryTarget;
            SecondaryUnit = secondaryUnit;
            ProgressSummary = progressSummary;
            HintText = hintText;
        }
    }
}
