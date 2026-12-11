using System;
using VikingLib.Stats;

namespace VikingNutrition.Data
{
    /// <summary>
    /// Progression biome tiers governing food base stat re-budgeting and achievement groupings.
    /// </summary>
    public enum FoodBiomeTier
    {
        Meadows = 0,
        BlackForest = 1,
        Ocean = 2,
        Swamp = 3,
        Mountain = 4,
        Plains = 5,
        Mistlands = 6,
        Ashlands = 7,
        DeepNorth = 8
    }

    /// <summary>
    /// Culinary archetype flags used for base scaling exceptions (Jerky, Raw),
    /// auto-classification, and cross-biome Spice of Life achievements.
    /// </summary>
    [Flags]
    public enum FoodCategoryFlags
    {
        None = 0,
        Raw = 1 << 0,
        Meat = 1 << 1,
        Fish = 1 << 2,
        SoupStew = 1 << 3,
        Baked = 1 << 4,
        Sweet = 1 << 5,
        Eitr = 1 << 6,
        Feast = 1 << 7,
        Jerky = 1 << 8
    }

    /// <summary>
    /// Authoritative nutrition profile for a single edible prefab (vanilla, Bog Witch Feast,
    /// Deep North, modded auto-classified, or JSON-overridden).
    /// </summary>
    public sealed class FoodProfile
    {
        public string PrefabName { get; }
        public FoodBiomeTier Biome { get; }
        public FoodCategoryFlags Categories { get; }

        /// <summary>
        /// Optional explicit base multiplier override (null uses biome tier or Jerky config multiplier).
        /// </summary>
        public float? BaseMultiplierOverride { get; }

        /// <summary>
        /// Optional single signature stat granted while active and mirrored into Long-Horizon Echoes.
        /// Strictly constrained to VikingNutrition's grounded 17-stat palette (never FoodDurationMultiplier).
        /// </summary>
        public CharacterStatType? SignatureStat { get; }

        /// <summary>
        /// Base magnitude of <see cref="SignatureStat"/> at 100% fullness.
        /// For percentage/efficiency stats: decimal fraction (e.g. 0.05 = +5%).
        /// For Resistance* stats: positive damage reduction fraction (e.g. 0.05 = 5% reduction -> 0.95x multiplier).
        /// For flat stats (BodyArmor, HealthRegen): physical units (armor pts or HP/s).
        /// </summary>
        public float SignatureValue { get; }

        /// <summary>
        /// Baseline Long-Horizon Echo strength fraction (e.g. 0.0 for trivial raw snacks,
        /// 0.02 for jerky, 0.10 for standard cooked meals, 0.13 for Bog Witch Feasts).
        /// Scaled proportionally by ModConfig.DefaultEchoStrength / 0.10f when non-zero.
        /// </summary>
        public float LongTermStrength { get; }

        /// <summary>
        /// Per-item duration multiplier stacked on top of ModConfig.DefaultEchoDurationMultiplier (default 1.0f -> 8x burn time).
        /// </summary>
        public float LongTermDurationMultiplier { get; }

        public bool IsAutoClassified { get; }
        public bool IsOverridden { get; }

        public bool IsTrivialRaw => (Categories & FoodCategoryFlags.Raw) != 0 && LongTermStrength <= 0.0001f;
        public bool IsJerky => (Categories & FoodCategoryFlags.Jerky) != 0;
        public bool IsFeast => (Categories & FoodCategoryFlags.Feast) != 0;

        public FoodProfile(
            string prefabName,
            FoodBiomeTier biome,
            FoodCategoryFlags categories,
            CharacterStatType? signatureStat,
            float signatureValue,
            float longTermStrength = 0.10f,
            float longTermDurationMultiplier = 1.0f,
            float? baseMultiplierOverride = null,
            bool isAutoClassified = false,
            bool isOverridden = false)
        {
            PrefabName = prefabName;
            Biome = biome;
            Categories = categories;
            SignatureStat = signatureStat;
            SignatureValue = signatureStat.HasValue ? signatureValue : 0f;
            LongTermStrength = longTermStrength < 0f ? 0f : longTermStrength;
            LongTermDurationMultiplier = longTermDurationMultiplier > 0.01f ? longTermDurationMultiplier : 1.0f;
            BaseMultiplierOverride = baseMultiplierOverride;
            IsAutoClassified = isAutoClassified;
            IsOverridden = isOverridden;
        }

        public FoodProfile WithOverride(
            FoodBiomeTier? biome = null,
            FoodCategoryFlags? categories = null,
            float? baseMultiplierOverride = null,
            bool clearBaseOverride = false,
            CharacterStatType? signatureStat = null,
            bool clearSignatureStat = false,
            float? signatureValue = null,
            float? longTermStrength = null,
            float? longTermDurationMultiplier = null)
        {
            var resolvedSigStat = clearSignatureStat
                ? (CharacterStatType?)null
                : (signatureStat ?? SignatureStat);

            var resolvedBaseOverride = clearBaseOverride
                ? (float?)null
                : (baseMultiplierOverride ?? BaseMultiplierOverride);

            return new FoodProfile(
                PrefabName,
                biome ?? Biome,
                categories ?? Categories,
                resolvedSigStat,
                signatureValue ?? SignatureValue,
                longTermStrength ?? LongTermStrength,
                longTermDurationMultiplier ?? LongTermDurationMultiplier,
                resolvedBaseOverride,
                IsAutoClassified,
                isOverridden: true);
        }
    }
}
