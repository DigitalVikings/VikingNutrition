using System;
using System.Collections.Generic;
using VikingLib.Stats;
using VikingNutrition.Core;
using VikingNutrition.Data;

namespace VikingNutrition.Achievements
{
    /// <summary>
    /// Curated registry of all 32 Spice of Life culinary achievements:
    /// - 9 Biome Tables (1 per biome: Meadows through Deep North, including Ocean)
    /// - 14 Cross-Biome Culinary Sets (7 culinary disciplines × 2 tiers)
    /// - 6 Lifetime Unique &amp; Cooked Serving Milestones
    /// - 3 Iconic &amp; Realm Feats
    ///
    /// Every unique dish threshold is strictly &lt;= available vanilla non-raw foods in FoodCatalog.
    /// Permanent MaxEitr / Magic rewards are strictly gated to Mistlands+ / Arcane achievements.
    /// </summary>
    public static class AchievementCatalog
    {
        /// <summary>
        /// The 8 main terrestrial progression biomes evaluated by <c>Taste of Every Realm</c>.
        /// </summary>
        public static readonly FoodBiomeTier[] MainRealms =
        {
            FoodBiomeTier.Meadows,
            FoodBiomeTier.BlackForest,
            FoodBiomeTier.Swamp,
            FoodBiomeTier.Mountain,
            FoodBiomeTier.Plains,
            FoodBiomeTier.Mistlands,
            FoodBiomeTier.Ashlands,
            FoodBiomeTier.DeepNorth
        };

        private static readonly List<AchievementDefinition> _all = new(32);
        private static readonly Dictionary<string, AchievementDefinition> _byId = new(StringComparer.OrdinalIgnoreCase);
        private static bool _initialized;

        public static int Count
        {
            get
            {
                EnsureInitialized();
                return _all.Count;
            }
        }

        public static IReadOnlyList<AchievementDefinition> All
        {
            get
            {
                EnsureInitialized();
                return _all;
            }
        }

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _all.Clear();
            _byId.Clear();

            PopulateAchievements();
        }

        public static bool TryGetById(string id, out AchievementDefinition definition)
        {
            EnsureInitialized();
            return _byId.TryGetValue(id, out definition!);
        }

        public static string GetCategoryDisplayName(AchievementCategory category) => category switch
        {
            AchievementCategory.Biomes => "Biomes",
            AchievementCategory.CulinarySets => "Culinary Sets",
            AchievementCategory.Milestones => "Milestones",
            AchievementCategory.Iconic => "Iconic",
            _ => category.ToString()
        };

        public static string GetCategoryShortTag(AchievementCategory category) => category switch
        {
            AchievementCategory.Biomes => "BIOME",
            AchievementCategory.CulinarySets => "CULINARY",
            AchievementCategory.Milestones => "MILESTONE",
            AchievementCategory.Iconic => "ICONIC",
            _ => "FEAT"
        };

        /// <summary>
        /// Returns true if <paramref name="profile"/> contributes toward <paramref name="def"/>.
        /// </summary>
        public static bool MatchesFood(AchievementDefinition def, FoodProfile? profile)
        {
            if (profile == null) return false;
            if (def.ExcludeTrivialRaw && profile.IsTrivialRaw) return false;

            return def.RuleKind switch
            {
                AchievementRuleKind.BiomeTable => profile.Biome == def.TargetBiome,
                AchievementRuleKind.CategoryServings => (profile.Categories & def.TargetCategory) != 0,
                AchievementRuleKind.CategoryUniqueAndServings => (profile.Categories & def.TargetCategory) != 0,
                AchievementRuleKind.LifetimeUnique => true,
                AchievementRuleKind.LifetimeCookedServings => true,
                AchievementRuleKind.SpecificPrefabServings =>
                    !string.IsNullOrEmpty(def.TargetPrefab) &&
                    string.Equals(profile.PrefabName, def.TargetPrefab, StringComparison.OrdinalIgnoreCase),
                AchievementRuleKind.EveryMainRealmServings => IsMainRealm(profile.Biome),
                _ => false
            };
        }

        public static bool IsMainRealm(FoodBiomeTier biome)
        {
            for (int i = 0; i < MainRealms.Length; i++)
            {
                if (MainRealms[i] == biome) return true;
            }
            return false;
        }

        /// <summary>
        /// Builds a concise, player-friendly sample/hint line showing qualifying or remaining dishes
        /// (or remaining realms) to pursue next.
        /// </summary>
        public static string BuildHintText(
            AchievementDefinition def,
            IReadOnlyDictionary<string, int> digestedCounts,
            bool isUnlocked)
        {
            if (isUnlocked)
            {
                return "Completed — permanent bonus active";
            }

            if (def.RuleKind == AchievementRuleKind.EveryMainRealmServings)
            {
                int targetPerRealm = def.GetScaledServings();
                var neededRealms = new List<string>(8);
                for (int i = 0; i < MainRealms.Length; i++)
                {
                    var realm = MainRealms[i];
                    int count = CountBiomeServings(realm, digestedCounts, excludeTrivialRaw: true);
                    if (count < targetPerRealm)
                    {
                        neededRealms.Add($"{NutritionStatHelper.GetBiomeDisplayName(realm)} ({count}/{targetPerRealm})");
                    }
                }

                if (neededRealms.Count == 0) return "All 8 realms nourished";
                return "Remaining: " + JoinLimited(neededRealms, 4);
            }

            if (def.RuleKind == AchievementRuleKind.SpecificPrefabServings && !string.IsNullOrEmpty(def.TargetPrefab))
            {
                string dishName = NutritionManager.GetLocalizedFoodName(def.TargetPrefab!);
                return $"Dish: {dishName} (requires 50% digestion per serving)";
            }

            if (def.RuleKind == AchievementRuleKind.LifetimeCookedServings)
            {
                return "Any cooked meal, soup, bread, jerky, or feast counts after 50% digestion";
            }

            // Prefer showing undigested qualifying dishes first, then popular qualifying dishes
            var undigested = new List<string>(6);
            var fallback = new List<string>(6);

            foreach (var profile in FoodCatalog.GetAllProfiles().Values)
            {
                if (!MatchesFood(def, profile)) continue;

                digestedCounts.TryGetValue(profile.PrefabName, out int eaten);
                if (eaten <= 0)
                {
                    if (undigested.Count < 5)
                    {
                        undigested.Add(NutritionManager.GetLocalizedFoodName(profile.PrefabName));
                    }
                }
                else if (fallback.Count < 4)
                {
                    fallback.Add(NutritionManager.GetLocalizedFoodName(profile.PrefabName));
                }

                if (undigested.Count >= 5 && fallback.Count >= 4) break;
            }

            if (undigested.Count > 0)
            {
                return "Try next: " + JoinLimited(undigested, 4);
            }

            if (fallback.Count > 0)
            {
                return "Qualifying: " + JoinLimited(fallback, 4);
            }

            return "Digest qualifying dishes past 50% to advance";
        }

        internal static int CountBiomeServings(
            FoodBiomeTier biome,
            IReadOnlyDictionary<string, int> digestedCounts,
            bool excludeTrivialRaw)
        {
            int total = 0;
            foreach (var kv in digestedCounts)
            {
                if (kv.Value <= 0) continue;
                if (!FoodCatalog.TryGetProfile(kv.Key, out var profile)) continue;
                if (excludeTrivialRaw && profile.IsTrivialRaw) continue;
                if (profile.Biome == biome)
                {
                    total += kv.Value;
                }
            }
            return total;
        }

        private static string JoinLimited(List<string> items, int maxShown)
        {
            if (items.Count <= maxShown)
            {
                return string.Join(", ", items);
            }

            int remaining = items.Count - maxShown;
            return string.Join(", ", items.GetRange(0, maxShown)) + $" (+{remaining} more)";
        }

        private static void Register(AchievementDefinition def)
        {
            _all.Add(def);
            _byId[def.Id] = def;
        }

        private static void PopulateAchievements()
        {
            // =================================================================
            // 1. BIOME TABLES (9 Achievements — verified <= available non-raw)
            //    Meadows (4/6), BlackForest (5/8), Ocean (3/3), Swamp (5/5),
            //    Mountain (4/7), Plains (5/6), Mistlands (6/13), Ashlands (6/13),
            //    DeepNorth (5/16)
            // =================================================================

            Register(new AchievementDefinition(
                id: "biome_meadows",
                title: "Meadows Forager",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest {unique} unique prepared Meadows dishes and {servings} Meadows servings.",
                baseRequiredServings: 30,
                requiredUnique: 4,
                targetBiome: FoodBiomeTier.Meadows,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 3f),
                    new AchievementReward(CharacterStatType.MaxStamina, 3f),
                    new AchievementReward(CharacterStatType.ToolStaminaEfficiency, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "biome_blackforest",
                title: "Black Forest Cook",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest {unique} unique prepared Black Forest dishes and {servings} Black Forest servings.",
                baseRequiredServings: 40,
                requiredUnique: 5,
                targetBiome: FoodBiomeTier.BlackForest,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 3f),
                    new AchievementReward(CharacterStatType.MaxStamina, 3f),
                    new AchievementReward(CharacterStatType.SprintEfficiency, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "biome_ocean",
                title: "Salt & Serpent",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest all {unique} Ocean dishes and {servings} Ocean servings.",
                baseRequiredServings: 20,
                requiredUnique: 3,
                targetBiome: FoodBiomeTier.Ocean,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 3f),
                    new AchievementReward(CharacterStatType.MaxStamina, 3f),
                    new AchievementReward(CharacterStatType.SwimSpeed, 0.03f)
                }));

            Register(new AchievementDefinition(
                id: "biome_swamp",
                title: "Swamp Gourmand",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest {unique} unique Swamp dishes and {servings} Swamp servings.",
                baseRequiredServings: 45,
                requiredUnique: 5,
                targetBiome: FoodBiomeTier.Swamp,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 4f),
                    new AchievementReward(CharacterStatType.MaxStamina, 3f),
                    new AchievementReward(CharacterStatType.ResistancePoison, 0.04f)
                }));

            Register(new AchievementDefinition(
                id: "biome_mountain",
                title: "Mountain Climber",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest {unique} unique prepared Mountain dishes and {servings} Mountain servings.",
                baseRequiredServings: 45,
                requiredUnique: 4,
                targetBiome: FoodBiomeTier.Mountain,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 4f),
                    new AchievementReward(CharacterStatType.MaxStamina, 4f),
                    new AchievementReward(CharacterStatType.RunSpeed, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "biome_plains",
                title: "Plains Hearth",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest {unique} unique prepared Plains dishes and {servings} Plains servings.",
                baseRequiredServings: 50,
                requiredUnique: 5,
                targetBiome: FoodBiomeTier.Plains,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 4f),
                    new AchievementReward(CharacterStatType.MaxStamina, 4f),
                    new AchievementReward(CharacterStatType.BodyArmor, 1.5f)
                }));

            Register(new AchievementDefinition(
                id: "biome_mistlands",
                title: "Mistlands Alchemist",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest {unique} unique prepared Mistlands dishes and {servings} Mistlands servings.",
                baseRequiredServings: 50,
                requiredUnique: 6,
                targetBiome: FoodBiomeTier.Mistlands,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxStamina, 4f),
                    new AchievementReward(CharacterStatType.MaxEitr, 3f),
                    new AchievementReward(CharacterStatType.EitrRegen, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "biome_ashlands",
                title: "Ashlands Scorcher",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest {unique} unique prepared Ashlands dishes and {servings} Ashlands servings.",
                baseRequiredServings: 60,
                requiredUnique: 6,
                targetBiome: FoodBiomeTier.Ashlands,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 5f),
                    new AchievementReward(CharacterStatType.MaxEitr, 2f),
                    new AchievementReward(CharacterStatType.ResistanceElemental, 0.03f)
                }));

            Register(new AchievementDefinition(
                id: "biome_deepnorth",
                title: "Deep North Survivor",
                category: AchievementCategory.Biomes,
                ruleKind: AchievementRuleKind.BiomeTable,
                descriptionTemplate: "Digest {unique} unique prepared Deep North dishes and {servings} Deep North servings.",
                baseRequiredServings: 50,
                requiredUnique: 5,
                targetBiome: FoodBiomeTier.DeepNorth,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 5f),
                    new AchievementReward(CharacterStatType.MaxStamina, 5f),
                    new AchievementReward(CharacterStatType.DamageAgainstBosses, 0.02f)
                }));

            // =================================================================
            // 2. CROSS-BIOME CULINARY SETS (14 Achievements — 7 Sets × 2 Tiers)
            // =================================================================

            Register(new AchievementDefinition(
                id: "set_meat_1",
                title: "Hearty Butcher I",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} prepared meat servings across any biome.",
                baseRequiredServings: 60,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Meat,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.DamageMelee, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "set_meat_2",
                title: "Hearty Butcher II",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} prepared meat servings across any biome.",
                baseRequiredServings: 180,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Meat,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.DamageMelee, 0.03f),
                    new AchievementReward(CharacterStatType.BodyArmor, 1.5f)
                }));

            Register(new AchievementDefinition(
                id: "set_soup_1",
                title: "Kettle & Broth I",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} soup, stew, or porridge servings across any biome.",
                baseRequiredServings: 50,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.SoupStew,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.HealthRegen, 0.10f)
                }));

            Register(new AchievementDefinition(
                id: "set_soup_2",
                title: "Kettle & Broth II",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} soup, stew, or porridge servings across any biome.",
                baseRequiredServings: 150,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.SoupStew,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.HealthRegen, 0.15f),
                    new AchievementReward(CharacterStatType.FoodHealthEffectiveness, 0.03f)
                }));

            Register(new AchievementDefinition(
                id: "set_baked_1",
                title: "Master Baker I",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} baked bread, pie, wrap, or pastry servings.",
                baseRequiredServings: 45,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Baked,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.SprintEfficiency, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "set_baked_2",
                title: "Master Baker II",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} baked bread, pie, wrap, or pastry servings.",
                baseRequiredServings: 140,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Baked,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.FoodStaminaEffectiveness, 0.03f),
                    new AchievementReward(CharacterStatType.ResistancePhysical, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "set_fish_1",
                title: "Angler's Table I",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} cooked fish or sea-serpent servings.",
                baseRequiredServings: 30,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Fish,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.SwimSpeed, 0.03f)
                }));

            Register(new AchievementDefinition(
                id: "set_fish_2",
                title: "Angler's Table II",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} cooked fish or sea-serpent servings.",
                baseRequiredServings: 90,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Fish,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.DamageRanged, 0.03f),
                    new AchievementReward(CharacterStatType.AttackSpeed, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "set_sweet_1",
                title: "Sweet Tooth I",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} prepared jam, sweet drink, or confection servings.",
                baseRequiredServings: 45,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Sweet,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.StaminaRegen, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "set_sweet_2",
                title: "Sweet Tooth II",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} prepared jam, sweet drink, or confection servings.",
                baseRequiredServings: 130,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Sweet,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.StaminaRegen, 0.03f),
                    new AchievementReward(CharacterStatType.RunSpeed, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "set_eitr_1",
                title: "Arcane Palate I",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} prepared Eitr-infused servings.",
                baseRequiredServings: 35,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Eitr,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxEitr, 2f),
                    new AchievementReward(CharacterStatType.DamageMagic, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "set_eitr_2",
                title: "Arcane Palate II",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} prepared Eitr-infused servings.",
                baseRequiredServings: 110,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Eitr,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxEitr, 2f),
                    new AchievementReward(CharacterStatType.DamageMagic, 0.03f),
                    new AchievementReward(CharacterStatType.EitrRegen, 0.03f)
                }));

            Register(new AchievementDefinition(
                id: "set_feast_1",
                title: "Banquet Host I",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} servings from placed Feasts.",
                baseRequiredServings: 20,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Feast,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.ToolStaminaEfficiency, 0.02f),
                    new AchievementReward(CharacterStatType.FoodHealthEffectiveness, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "set_feast_2",
                title: "Banquet Host II",
                category: AchievementCategory.CulinarySets,
                ruleKind: AchievementRuleKind.CategoryServings,
                descriptionTemplate: "Digest {servings} servings from placed Feasts.",
                baseRequiredServings: 60,
                requiredUnique: 0,
                targetCategory: FoodCategoryFlags.Feast,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.FoodStaminaEffectiveness, 0.03f),
                    new AchievementReward(CharacterStatType.ResistancePhysical, 0.02f)
                }));

            // =================================================================
            // 3. LIFETIME UNIQUE & TOTAL MILESTONES (6 Achievements)
            //    Unique counts include all 97 curated + modded foods (max req 75)
            //    Total counts require prepared (non-raw) meals
            // =================================================================

            Register(new AchievementDefinition(
                id: "mile_unique_15",
                title: "Curious Eater",
                category: AchievementCategory.Milestones,
                ruleKind: AchievementRuleKind.LifetimeUnique,
                descriptionTemplate: "Properly digest {unique} unique dishes of any kind.",
                baseRequiredServings: 0,
                requiredUnique: 15,
                excludeTrivialRaw: false,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 2f),
                    new AchievementReward(CharacterStatType.MaxStamina, 2f)
                }));

            Register(new AchievementDefinition(
                id: "mile_unique_35",
                title: "Seasoned Traveler",
                category: AchievementCategory.Milestones,
                ruleKind: AchievementRuleKind.LifetimeUnique,
                descriptionTemplate: "Properly digest {unique} unique dishes of any kind.",
                baseRequiredServings: 0,
                requiredUnique: 35,
                excludeTrivialRaw: false,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.RunSpeed, 0.02f),
                    new AchievementReward(CharacterStatType.StaminaRegen, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "mile_unique_55",
                title: "Worldly Palate",
                category: AchievementCategory.Milestones,
                ruleKind: AchievementRuleKind.LifetimeUnique,
                descriptionTemplate: "Properly digest {unique} unique dishes of any kind.",
                baseRequiredServings: 0,
                requiredUnique: 55,
                excludeTrivialRaw: false,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.AttackSpeed, 0.02f),
                    new AchievementReward(CharacterStatType.ResistancePhysical, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "mile_unique_75",
                title: "Grand Gourmand",
                category: AchievementCategory.Milestones,
                ruleKind: AchievementRuleKind.LifetimeUnique,
                descriptionTemplate: "Properly digest {unique} unique dishes across the Tenth World.",
                baseRequiredServings: 0,
                requiredUnique: 75,
                excludeTrivialRaw: false,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.DamageAgainstBosses, 0.03f),
                    new AchievementReward(CharacterStatType.ResistanceElemental, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "mile_total_250",
                title: "Iron Stomach I",
                category: AchievementCategory.Milestones,
                ruleKind: AchievementRuleKind.LifetimeCookedServings,
                descriptionTemplate: "Digest {servings} total prepared (non-raw) servings.",
                baseRequiredServings: 250,
                requiredUnique: 0,
                excludeTrivialRaw: true,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 3f),
                    new AchievementReward(CharacterStatType.MaxStamina, 3f),
                    new AchievementReward(CharacterStatType.ResistancePoison, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "mile_total_600",
                title: "Iron Stomach II",
                category: AchievementCategory.Milestones,
                ruleKind: AchievementRuleKind.LifetimeCookedServings,
                descriptionTemplate: "Digest {servings} total prepared (non-raw) servings.",
                baseRequiredServings: 600,
                requiredUnique: 0,
                excludeTrivialRaw: true,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.DamageRanged, 0.03f),
                    new AchievementReward(CharacterStatType.DamageMelee, 0.02f),
                    new AchievementReward(CharacterStatType.ToolStaminaEfficiency, 0.02f)
                }));

            // =================================================================
            // 4. ICONIC & REALM FEATS (3 Achievements)
            // =================================================================

            Register(new AchievementDefinition(
                id: "iconic_leviathan",
                title: "Leviathan's Table",
                category: AchievementCategory.Iconic,
                ruleKind: AchievementRuleKind.SpecificPrefabServings,
                descriptionTemplate: "Digest {servings} bowls of Serpent Stew.",
                baseRequiredServings: 10,
                requiredUnique: 0,
                targetPrefab: "SerpentStew",
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.SwimSpeed, 0.04f),
                    new AchievementReward(CharacterStatType.DamageAgainstBosses, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "iconic_royal_banquet",
                title: "Royal Banquet",
                category: AchievementCategory.Iconic,
                ruleKind: AchievementRuleKind.CategoryUniqueAndServings,
                descriptionTemplate: "Digest {unique} unique Feasts and {servings} total Feast servings.",
                baseRequiredServings: 25,
                requiredUnique: 5,
                targetCategory: FoodCategoryFlags.Feast,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.MaxHealth, 3f),
                    new AchievementReward(CharacterStatType.MaxStamina, 3f),
                    new AchievementReward(CharacterStatType.AttackSpeed, 0.02f)
                }));

            Register(new AchievementDefinition(
                id: "iconic_every_realm",
                title: "Taste of Every Realm",
                category: AchievementCategory.Iconic,
                ruleKind: AchievementRuleKind.EveryMainRealmServings,
                descriptionTemplate: "Digest at least {servings} prepared servings in each of the 8 main biomes.",
                baseRequiredServings: 10,
                requiredUnique: MainRealms.Length,
                excludeTrivialRaw: true,
                rewards: new[]
                {
                    new AchievementReward(CharacterStatType.ResistanceElemental, 0.03f),
                    new AchievementReward(CharacterStatType.DamageAgainstBosses, 0.03f),
                    new AchievementReward(CharacterStatType.SprintEfficiency, 0.02f)
                }));
        }
    }
}
